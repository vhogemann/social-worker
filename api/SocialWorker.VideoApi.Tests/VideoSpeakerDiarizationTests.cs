using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Tools;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Agent.Tools;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class VideoSpeakerDiarizationTests
{
    [Fact]
    public void VideoSpeakerHelper_AndProjectSpeakerNames_NormalizeAndResolveLabels()
    {
        var project = VideoProject.Create(Guid.NewGuid(), "Interview");
        project.UpdateSpeakerNames(new Dictionary<string, string>
        {
            [" SPEAKER_00 "] = " Victor ",
            ["SPEAKER_01"] = "   ",
            ["SPEAKER_02"] = new string('A', 120)
        });

        var names = project.GetSpeakerNames();
        Assert.Equal("Victor", names["SPEAKER_00"]);
        Assert.False(names.ContainsKey("SPEAKER_01"));
        Assert.Equal(80, names["SPEAKER_02"].Length);

        Assert.Equal("Victor", VideoSpeakerHelper.ResolveDisplayName("SPEAKER_00", names));
        Assert.Equal("Speaker 2", VideoSpeakerHelper.ResolveDisplayName("SPEAKER_01", names));
        Assert.Equal("CustomGuest", VideoSpeakerHelper.ResolveDisplayName("CustomGuest", names));
        Assert.Null(VideoSpeakerHelper.ResolveDisplayName(null, names));
        Assert.Equal("[Victor]: Hello", VideoSpeakerHelper.FormatPrefixedLine("Hello", "SPEAKER_00", names));
    }

    [Fact]
    public async Task ProjectService_PackageBuilder_AndGetVideoState_ExposeSpeakerNamesAndLabels()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, options);
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(options);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Podcast Episode");
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(20.0, 1920, 1080, 30.0, "audio.wav", "proxy.mp4", "[]", "[]");

        var clip = VideoSourceClip.Create(project.Id, 1, "Main Mic");
        clip.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            10.0,
            "Welcome guest Thanks for having me",
            [
                new TranscriptSegmentDto(0, 0.0, 4.0, "Welcome guest", [], "SPEAKER_00"),
                new TranscriptSegmentDto(1, 4.5, 9.0, "Thanks for having me", [], "SPEAKER_01")
            ],
            ["SPEAKER_00", "SPEAKER_01"])));
        clip.MarkReady(transcriptRel);
        project.ApplyTranscriptAndInitialEdl(
            transcriptRel,
            "en",
            JsonSerializer.Serialize(new VideoEdl
            {
                Segments = [new VideoEdlSegment { Id = "seg_1", ClipId = clip.Id, SourceStart = 0.0, SourceEnd = 10.0 }]
            }),
            1);

        var primaryVersion = VideoProjectVersion.CreatePrimaryFromProject(project);
        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.Add(clip);
        testDb.Db.VideoProjectVersions.Add(primaryVersion);
        await testDb.Db.SaveChangesAsync();

        var projectService = new VideoProjectService(
            testDb.Db,
            new VideoEdlValidator(),
            edlBuilder,
            packageBuilder,
            signedUrls,
            new FakeBackgroundTaskQueue(),
            options,
            NullLogger<VideoProjectService>.Instance);

        var updated = await projectService.UpdateSpeakerNamesAsync(
            userId,
            project.Id,
            new UpdateSpeakerNamesRequest(new Dictionary<string, string>
            {
                ["SPEAKER_00"] = "Victor",
                ["SPEAKER_01"] = "Ada"
            }));

        Assert.True(updated.IsSuccess);
        Assert.Equal("Victor", updated.Value!["SPEAKER_00"]);

        var detail = await projectService.GetDetailAsync(userId, project.Id);
        Assert.True(detail.IsSuccess);
        Assert.Equal("Ada", detail.Value!.SpeakerNames!["SPEAKER_01"]);

        var package = await packageBuilder.BuildPackageAsync(project, primaryVersion);
        Assert.Contains("[Victor]: Welcome guest", package.TranscriptText);
        Assert.Contains("[Ada]: Thanks for having me", package.TranscriptText);
        Assert.Equal("SPEAKER_00", package.TranscriptSegments[0].Speaker);

        var tool = new GetVideoStateTool(testDb.Db, packageBuilder, edlBuilder, signedUrls);
        var state = await tool.ExecuteAsync(
            new GetVideoStateArgs(ProjectId: project.Id, IncludeTranscriptSegments: true),
            new AgentToolContext(userId, CancellationToken: CancellationToken.None));
        var stateJson = JsonSerializer.Serialize(state);
        Assert.Contains("\"Victor\"", stateJson);
        Assert.Contains("\"Ada\"", stateJson);
        Assert.Contains("SPEAKER_00", stateJson);
    }

    [Fact]
    public async Task VideoMetadataGenerator_IncludesResolvedSpeakerNamesInPrompt()
    {
        var adapter = new FakeLlmAdapter();
        var generator = new VideoMetadataGenerator(
            adapter,
            new FakeCredentialsResolver(),
            NullLogger<VideoMetadataGenerator>.Instance);

        var project = VideoProject.Create(Guid.NewGuid(), "Untitled Video");
        project.UpdateSpeakerNames(new Dictionary<string, string> { ["SPEAKER_00"] = "Victor" });
        var version = VideoProjectVersion.CreatePrimaryFromProject(project);

        var result = await generator.GenerateAsync(new VideoMetadataGenerationContext(
            project,
            version,
            "Opening remarks. Guest answer.",
            [
                new TranscriptSegmentDto(0, 0.0, 4.0, "Opening remarks.", [], "SPEAKER_00"),
                new TranscriptSegmentDto(1, 5.0, 9.0, "Guest answer.", [], "SPEAKER_01")
            ],
            12.0));

        Assert.NotNull(result);
        var userPrompt = adapter.LastRequest!.Messages[1].Content?.ToString();
        Assert.Contains("[00:00 | Victor] Opening remarks.", userPrompt);
        Assert.Contains("[00:05 | Speaker 2] Guest answer.", userPrompt);
    }

    [Fact]
    public async Task VideoIngestTaskHandler_RequestsDiarization()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var project = VideoProject.Create(Guid.NewGuid(), "Diarized Clip");
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            5.0,
            "Hi there",
            [new TranscriptSegmentDto(0, 0.0, 4.0, "Hi there", [], "SPEAKER_00")],
            ["SPEAKER_00"])));

        var fakeTranscriber = new CapturingTranscriberClient(transcriptRel);
        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            new StubVideoEngineClient(project.Id),
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance);

        var res = await handler.ExecuteAsync(
            new VideoIngestTaskPayload(project.Id),
            new FakeTaskExecutionContext(),
            CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, res.Outcome);
        Assert.NotNull(fakeTranscriber.LastRequest);
        Assert.True(fakeTranscriber.LastRequest!.Diarize);
    }

    private sealed class CapturingTranscriberClient(string transcriptRel) : ITranscriberClient
    {
        public TranscriberFileRequest? LastRequest { get; private set; }

        public Task<TranscriberFileResponse> TranscribeFileAsync(TranscriberFileRequest request, CancellationToken ct = default)
        {
            LastRequest = request;
            return Task.FromResult(new TranscriberFileResponse("success", transcriptRel, 5.0, "en", null, ["SPEAKER_00"]));
        }
    }

    private sealed class StubVideoEngineClient(Guid projectId) : IVideoEngineClient
    {
        public Task<VideoEngineProbeResponse> ProbeAsync(VideoEngineProbeRequest request, CancellationToken ct = default)
            => Task.FromResult(new VideoEngineProbeResponse(5.0, 1920, 1080, 30.0, 0, true, "h264", 1_000_000));

        public Task<VideoEngineAnalyzeResponse> AnalyzeAsync(VideoEngineAnalyzeRequest request, CancellationToken ct = default)
            => Task.FromResult(new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(5.0, 1920, 1080, 30.0, 0, true, "h264", 1_000_000),
                $"projects/{projectId:D}/audio.wav",
                $"projects/{projectId:D}/proxy.mp4",
                [],
                [0.5]));

        public Task<VideoEngineRenderStartResponse> StartRenderAsync(VideoEngineRenderRequest request, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<VideoEngineRenderStatusResponse> GetRenderStatusAsync(string jobId, CancellationToken ct = default)
            => throw new NotSupportedException();
    }

    private sealed class FakeCredentialsResolver : IVideoLlmCredentialsResolver
    {
        public Task<LlmCredentials> ResolveForUserAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(new LlmCredentials("https://example.invalid/v1", "test-key", "gpt-test"));

        public Task<string> ResolveOpenRouterApiKeyAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult("test-key");
    }

    private sealed class FakeLlmAdapter : ILlmProviderAdapter
    {
        public OpenAiModels.ChatCompletionRequest? LastRequest { get; private set; }

        public Task<OpenAiModels.ChatCompletionResponse?> CompleteAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            CancellationToken ct)
        {
            LastRequest = request;
            return Task.FromResult<OpenAiModels.ChatCompletionResponse?>(new OpenAiModels.ChatCompletionResponse
            {
                Choices =
                [
                    new OpenAiModels.ChatCompletionChoice
                    {
                        Message = new OpenAiModels.ChatCompletionMessage
                        {
                            Role = "assistant",
                            Content = "{\"title\":\"Test Title\",\"description\":\"Test Description\"}"
                        }
                    }
                ]
            });
        }

        public async IAsyncEnumerable<OpenAiModels.StreamChunk> CompleteStreamAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }
    }
}
