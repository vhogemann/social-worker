using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Loop;
using SocialWorker.AgentCore.Streaming;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Agent.Tools;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Models;

namespace SocialWorker.VideoApi.Tests;

public class VideoAgentServiceTests
{
    [Fact]
    public async Task StreamChatAndAnswerQuestions_ExecutesToolsPersistsHistoryAndMarksBatchAnswered()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            MaxAgentToolRounds = 4
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "http://localhost:9999/v1",
            ApiKey = "test-key",
            Model = "test-model"
        });

        var packageBuilder = new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(studioOptions);
        var askTool = new AskUserQuestionsTool(testDb.Db);
        var tools = new IAgentTool[] { askTool };
        var writer = new ChatStreamWriter();
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);

        var adapter = new ScriptedLlmAdapter(
        [
            [
                ToolCallChunk("call_1", "ask_user_questions", "{\"contextSummary\":\"Need pacing choice\",\"questions\":[{\"id\":\"q1\",\"prompt\":\"Keep intro?\",\"options\":[{\"id\":\"yes\",\"label\":\"Yes\"}]}]}")
            ],
            [
                TextChunk("I have posted a quick question card for you.")
            ],
            [
                TextChunk("Got it, keeping the intro.")
            ]
        ]);

        var runner = new AgentToolLoopRunner(adapter, executor, writer, NullLogger<AgentToolLoopRunner>.Instance);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);
        var agentService = new VideoAgentService(
            testDb.Db,
            packageBuilder,
            edlBuilder,
            tools,
            runner,
            writer,
            credentialsResolver,
            studioOptions,
            NullLogger<VideoAgentService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Agent Test Project");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var ctx1 = new DefaultHttpContext();
        ctx1.Response.Body = new MemoryStream();
        var chatRes = await agentService.StreamChatAsync(
            userId,
            project.Id,
            new VideoChatRequest("Please review pacing and ask me before cutting."),
            ctx1.Response);

        Assert.True(chatRes.IsSuccess);
        ctx1.Response.Body.Position = 0;
        var sseOutput = await new StreamReader(ctx1.Response.Body).ReadToEndAsync();
        Assert.Contains("ask_user_questions", sseOutput);
        Assert.Contains("question card", sseOutput);

        var historyRes = await agentService.GetChatHistoryAsync(userId, project.Id);
        Assert.True(historyRes.IsSuccess);
        Assert.Equal(2, historyRes.Value!.Messages.Count);
        Assert.Single(historyRes.Value.QuestionBatches);
        var batch = historyRes.Value.QuestionBatches[0];
        Assert.False(batch.IsAnswered);

        var ctx2 = new DefaultHttpContext();
        ctx2.Response.Body = new MemoryStream();
        var ansRes = await agentService.AnswerQuestionsAsync(
            userId,
            project.Id,
            new AnswerQuestionsRequest(batch.BatchId, [new VideoAgentQuestionAnswer("q1", ["yes"], null)]),
            ctx2.Response);

        Assert.True(ansRes.IsSuccess);
        var updatedHistory = await agentService.GetChatHistoryAsync(userId, project.Id);
        Assert.True(updatedHistory.Value!.QuestionBatches[0].IsAnswered);
        Assert.Equal(4, updatedHistory.Value.Messages.Count);
    }

    [Fact]
    public async Task StreamChat_UsesActiveDatabaseLlmProviderInsteadOfStaleLlmOptions()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            MaxAgentToolRounds = 4
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "https://192.168.0.216/api/v1",
            ApiKey = "stale-key",
            Model = "stale-model"
        });

        testDb.Db.LlmProviders.Add(new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "OpenRouter",
            ProviderType = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "sk-db-openrouter",
            Model = "auto",
            IsDefault = true,
            IsActive = true
        });
        await testDb.Db.SaveChangesAsync();

        var packageBuilder = new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(studioOptions);
        var tools = Array.Empty<IAgentTool>();
        var writer = new ChatStreamWriter();
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var adapter = new ScriptedLlmAdapter([[TextChunk("Ready to edit.")]]);
        var runner = new AgentToolLoopRunner(adapter, executor, writer, NullLogger<AgentToolLoopRunner>.Instance);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);
        var agentService = new VideoAgentService(
            testDb.Db,
            packageBuilder,
            edlBuilder,
            tools,
            runner,
            writer,
            credentialsResolver,
            studioOptions,
            NullLogger<VideoAgentService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "DB Provider Test");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var res = await agentService.StreamChatAsync(
            userId,
            project.Id,
            new VideoChatRequest("Tighten the intro"),
            ctx.Response);

        Assert.True(res.IsSuccess);
        Assert.Single(adapter.CapturedCalls);
        Assert.Equal("https://openrouter.ai/api/v1", adapter.CapturedCalls[0].Credentials.BaseUrl);
        Assert.Equal("sk-db-openrouter", adapter.CapturedCalls[0].Credentials.ApiKey);
        Assert.Equal("auto", adapter.CapturedCalls[0].Credentials.Model);
        Assert.Equal("auto", adapter.CapturedCalls[0].Request.Model);
    }

    [Fact]
    public async Task StreamChat_SystemPromptIncludesOverlaySizeGuideAndAssetVisibilityWarnings()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            MaxAgentToolRounds = 4
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "http://localhost:9999/v1",
            ApiKey = "test-key",
            Model = "test-model"
        });

        var packageBuilder = new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(studioOptions);
        var tools = Array.Empty<IAgentTool>();
        var writer = new ChatStreamWriter();
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var adapter = new ScriptedLlmAdapter([[TextChunk("Using fullscreen for the diagram.")]]);
        var runner = new AgentToolLoopRunner(adapter, executor, writer, NullLogger<AgentToolLoopRunner>.Instance);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);
        var agentService = new VideoAgentService(
            testDb.Db,
            packageBuilder,
            edlBuilder,
            tools,
            runner,
            writer,
            credentialsResolver,
            studioOptions,
            NullLogger<VideoAgentService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(
            userId,
            "Portrait Overlay Sizing",
            aspectRatio: VideoAspectRatio.Portrait9x16);
        var diagram = VideoVisualAsset.Create(
            project.Id,
            VideoVisualAssetKind.Diagram,
            "Diesel flow",
            $"projects/{project.Id:D}/assets/diagram.png",
            1200,
            675);
        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoVisualAssets.Add(diagram);
        await testDb.Db.SaveChangesAsync();

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var res = await agentService.StreamChatAsync(
            userId,
            project.Id,
            new VideoChatRequest("Place the diagram cleanly."),
            ctx.Response);

        Assert.True(res.IsSuccess);
        Assert.Single(adapter.CapturedCalls);
        var systemPrompt = adapter.CapturedCalls[0].Request.Messages[0].Content?.ToString() ?? string.Empty;
        Assert.Contains("fullscreen", systemPrompt);
        Assert.Contains("split_top", systemPrompt);
        Assert.Contains("pip_top_right", systemPrompt);
        Assert.Contains("498x576px", systemPrompt);
        Assert.Contains("498x280", systemPrompt);
        Assert.Contains("recommended=[fullscreen, split_top]", systemPrompt);
    }

    [Fact]
    public async Task StreamChat_ViewVideoAssetToolInjectsMultimodalImageUrlIntoNextTurn()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            MaxAgentToolRounds = 4
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "test-key",
            Model = "openai/gpt-4o"
        });

        var assetId = Guid.NewGuid();
        var fakeAssetService = new SingleInspectionAssetService(assetId);
        var tools = new IAgentTool[] { new ViewVideoAssetTool(fakeAssetService) };
        var writer = new ChatStreamWriter();
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var adapter = new ScriptedLlmAdapter(
        [
            [ToolCallChunk("call_view", "view_video_asset", JsonSerializer.Serialize(new { assetId }))],
            [TextChunk("The card text is clear and readable.")]
        ]);

        var runner = new AgentToolLoopRunner(adapter, executor, writer, NullLogger<AgentToolLoopRunner>.Instance);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);
        var agentService = new VideoAgentService(
            testDb.Db,
            new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance),
            new VideoBaselineEdlBuilder(studioOptions),
            tools,
            runner,
            writer,
            credentialsResolver,
            studioOptions,
            NullLogger<VideoAgentService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Vision Inspection Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var res = await agentService.StreamChatAsync(
            userId,
            project.Id,
            new VideoChatRequest("Check if my chart overlay is legible."),
            ctx.Response);

        Assert.True(res.IsSuccess);
        Assert.Equal(2, adapter.CapturedCalls.Count);
        var secondTurnMessages = adapter.CapturedCalls[1].Request.Messages;
        var userImageMsg = secondTurnMessages.LastOrDefault(m => m.Role == "user" && m.Content is Array);
        Assert.NotNull(userImageMsg);
        var serialized = JsonSerializer.Serialize(userImageMsg!.Content);
        Assert.Contains("image_url", serialized);
        Assert.Contains("data:image/png;base64,", serialized);
    }

    [Fact]
    public async Task StreamChat_SystemPromptListsMultipleSourceClipsAndGroupedTranscripts()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            MaxAgentToolRounds = 4
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "test-key",
            Model = "openai/gpt-4o"
        });

        var packageBuilder = new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(studioOptions);
        var tools = Array.Empty<IAgentTool>();
        var writer = new ChatStreamWriter();
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var adapter = new ScriptedLlmAdapter([[TextChunk("I can interleave Clip 2 before Clip 1.")]]);
        var runner = new AgentToolLoopRunner(adapter, executor, writer, NullLogger<AgentToolLoopRunner>.Instance);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);
        var agentService = new VideoAgentService(
            testDb.Db,
            packageBuilder,
            edlBuilder,
            tools,
            runner,
            writer,
            credentialsResolver,
            studioOptions,
            NullLogger<VideoAgentService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Multi Clip Storytelling");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Main Story");
        var clip2 = VideoSourceClip.Create(project.Id, 2, "Late Addendum");

        var t1Rel = $"projects/{project.Id:D}/clips/{clip1.Id:D}/transcript.json";
        var t2Rel = $"projects/{project.Id:D}/clips/{clip2.Id:D}/transcript.json";
        var t1Full = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip1.Id.ToString("D"), "transcript.json");
        var t2Full = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip2.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(t1Full)!);
        Directory.CreateDirectory(Path.GetDirectoryName(t2Full)!);
        await File.WriteAllTextAsync(t1Full, JsonSerializer.Serialize(new Features.Edl.Models.TranscriptDocumentDto(
            t1Rel, "en", 15.0, "Here is the main part.", [new Features.Edl.Models.TranscriptSegmentDto(0, 0.2, 5.0, "Here is the main part.", [])])));
        await File.WriteAllTextAsync(t2Full, JsonSerializer.Serialize(new Features.Edl.Models.TranscriptDocumentDto(
            t2Rel, "en", 10.0, "Actually start with this hook.", [new Features.Edl.Models.TranscriptSegmentDto(0, 0.1, 4.0, "Actually start with this hook.", [])])));

        clip1.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(15.0, 1920, 1080, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        clip1.MarkReady(t1Rel);

        clip2.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip2.Id:D}/raw.mp4");
        clip2.ApplyAnalysisResults(10.0, 1080, 1920, 30.0, "a2.wav", "p2.mp4", "[]", "[]");
        clip2.MarkReady(t2Rel);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.AddRange(clip1, clip2);
        await testDb.Db.SaveChangesAsync();

        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        var res = await agentService.StreamChatAsync(
            userId,
            project.Id,
            new VideoChatRequest("Reorder Clip 2 ahead of Clip 1."),
            ctx.Response);

        Assert.True(res.IsSuccess);
        Assert.Single(adapter.CapturedCalls);
        var systemPrompt = adapter.CapturedCalls[0].Request.Messages[0].Content?.ToString() ?? string.Empty;
        Assert.Contains("Source Clips:", systemPrompt);
        Assert.Contains($"=== Clip 1: Main Story (clipId: {clip1.Id:D}) ===", systemPrompt);
        Assert.Contains($"=== Clip 2: Late Addendum (clipId: {clip2.Id:D}) ===", systemPrompt);
        Assert.Contains("Here is the main part.", systemPrompt);
        Assert.Contains("Actually start with this hook.", systemPrompt);
    }

    [Fact]
    public async Task StreamChat_PerVersionChatAndPendingQuestions_AreIsolatedAndVisualToolUsesActiveVersionAspectRatio()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            MaxAgentToolRounds = 4
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "http://localhost:9999/v1",
            ApiKey = "test-key",
            Model = "test-model"
        });
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        var imageEngine = new RecordingImageEngineClient();
        var assetService = new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            null!,
            null!,
            signedUrls,
            credentialsResolver,
            null!,
            null!,
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Multi Version Agent", aspectRatio: VideoAspectRatio.Landscape16x9);
        var edlJson = JsonSerializer.Serialize(new SocialWorker.VideoApi.Features.Edl.Models.VideoEdl
        {
            AspectRatio = "16:9",
            Segments = [new SocialWorker.VideoApi.Features.Edl.Models.VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 20 }]
        });
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(20.0, 1920, 1080, 30.0, $"projects/{project.Id:D}/audio.wav", $"projects/{project.Id:D}/proxy.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl($"projects/{project.Id:D}/transcript.json", "en", edlJson, 1);

        var primary = VideoProjectVersion.CreatePrimaryFromProject(project);
        var shortEdlJson = JsonSerializer.Serialize(new SocialWorker.VideoApi.Features.Edl.Models.VideoEdl
        {
            AspectRatio = "9:16",
            Segments = [new SocialWorker.VideoApi.Features.Edl.Models.VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 10 }]
        });
        var shortVersion = VideoProjectVersion.Create(
            project.Id,
            versionIndex: 2,
            title: "Short Hook",
            kind: VideoVersionKind.Short,
            aspectRatio: VideoAspectRatio.Portrait9x16,
            framingMode: VideoFramingMode.Crop,
            targetDurationSeconds: 30,
            sourceVersionId: primary.Id,
            sourceEdlRevision: 1);
        shortVersion.ApplyEdlRevision(shortEdlJson, 1);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoProjectVersions.AddRange(primary, shortVersion);
        await testDb.Db.SaveChangesAsync();

        var askArgs = JsonSerializer.Serialize(new
        {
            contextSummary = "Pick candidate hooks",
            questions = new[]
            {
                new { id = "q1", prompt = "Which hook?", multiSelect = true, allowFreeText = false }
            }
        });
        var chartArgs = JsonSerializer.Serialize(new
        {
            type = "bar",
            title = "Hook Metrics",
            labels = new[] { "A", "B" },
            datasets = new[] { new { label = "Views", data = new[] { 10, 20 } } }
        });

        var adapter = new ScriptedLlmAdapter(
        [
            [ToolCallChunk("call_1", "ask_user_questions", askArgs)],
            [ToolCallChunk("call_2", "generate_video_chart", chartArgs)],
            [TextChunk("Created chart and pitched questions for Short Hook.")],
            [TextChunk("Primary Main Edit updated independently.")]
        ]);

        var tools = new IAgentTool[]
        {
            new AskUserQuestionsTool(testDb.Db),
            new GenerateVideoChartTool(assetService)
        };
        var packageBuilder = new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(studioOptions);
        var writer = new ChatStreamWriter();
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var runner = new AgentToolLoopRunner(adapter, executor, writer, NullLogger<AgentToolLoopRunner>.Instance);

        var agentService = new VideoAgentService(
            testDb.Db,
            packageBuilder,
            edlBuilder,
            tools,
            runner,
            writer,
            credentialsResolver,
            studioOptions,
            NullLogger<VideoAgentService>.Instance);

        var shortCtx = new DefaultHttpContext();
        shortCtx.Response.Body = new MemoryStream();
        var shortRes = await agentService.StreamChatAsync(
            userId,
            project.Id,
            shortVersion.Id,
            new VideoChatRequest("Build a chart and suggest cuts for the Short."),
            shortCtx.Response);
        Assert.True(shortRes.IsSuccess);
        Assert.Equal("9:16", imageEngine.LastChartAspectRatio);

        var primaryCtx = new DefaultHttpContext();
        primaryCtx.Response.Body = new MemoryStream();
        var primaryRes = await agentService.StreamChatAsync(
            userId,
            project.Id,
            primary.Id,
            new VideoChatRequest("Keep Main Edit focused."),
            primaryCtx.Response);
        Assert.True(primaryRes.IsSuccess);

        var shortHistory = await agentService.GetChatHistoryAsync(userId, project.Id, shortVersion.Id);
        Assert.True(shortHistory.IsSuccess);
        Assert.Equal(2, shortHistory.Value!.Messages.Count);
        Assert.Contains("Short Hook", shortHistory.Value.Messages[1].Content);
        Assert.Single(shortHistory.Value.QuestionBatches);

        var primaryHistory = await agentService.GetChatHistoryAsync(userId, project.Id, primary.Id);
        Assert.True(primaryHistory.IsSuccess);
        Assert.Equal(2, primaryHistory.Value!.Messages.Count);
        Assert.Contains("Main Edit", primaryHistory.Value.Messages[1].Content);
        Assert.Empty(primaryHistory.Value.QuestionBatches);
    }

    private sealed class RecordingImageEngineClient : IImageEngineClient
    {
        private static readonly byte[] OneByOnePng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

        public string? LastChartAspectRatio { get; private set; }

        public Task<ImageTransformResult> ResizeImageAsync(Stream stream, string mimeType, int maxDimension = 1200, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<ImageTransformResult> FormatAspectRatioAsync(Stream stream, string mimeType, string targetRatio = "1:1", string fitMode = "blur_padding", CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<byte[]> RenderTemplateAsync(string templateJson, IDictionary<string, string>? slots = null, IDictionary<string, (Stream Stream, string FileName, string MimeType)>? images = null, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<byte[]> RenderChartAsync(ChartRenderRequest request, CancellationToken ct = default)
        {
            LastChartAspectRatio = request.AspectRatio;
            return Task.FromResult(OneByOnePng);
        }

        public Task<byte[]> RenderDiagramAsync(DiagramRenderRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<byte[]> RenderLinkCardAsync(LinkCardRenderRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<bool> HealthCheckAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private static OpenAiModels.StreamChunk ToolCallChunk(string id, string name, string args)
        => new()
        {
            Choices =
            [
                new OpenAiModels.StreamChoice
                {
                    Delta = new OpenAiModels.StreamDelta
                    {
                        ToolCalls =
                        [
                            new OpenAiModels.StreamToolCall
                            {
                                Index = 0,
                                Id = id,
                                Function = new OpenAiModels.StreamToolCallFunction
                                {
                                    Name = name,
                                    Arguments = args
                                }
                            }
                        ]
                    },
                    FinishReason = "tool_calls"
                }
            ]
        };

    private static OpenAiModels.StreamChunk TextChunk(string text)
        => new()
        {
            Choices =
            [
                new OpenAiModels.StreamChoice
                {
                    Delta = new OpenAiModels.StreamDelta { Content = text },
                    FinishReason = "stop"
                }
            ]
        };

    private sealed class ScriptedLlmAdapter(Queue<List<OpenAiModels.StreamChunk>> turns) : ILlmProviderAdapter
    {
        public List<(OpenAiModels.ChatCompletionRequest Request, LlmCredentials Credentials)> CapturedCalls { get; } = [];

        public ScriptedLlmAdapter(IEnumerable<List<OpenAiModels.StreamChunk>> script)
            : this(new Queue<List<OpenAiModels.StreamChunk>>(script))
        {
        }

        public async IAsyncEnumerable<OpenAiModels.StreamChunk> CompleteStreamAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            [EnumeratorCancellation] CancellationToken ct)
        {
            CapturedCalls.Add((request, credentials));
            var chunks = turns.Count > 0 ? turns.Dequeue() : [];
            foreach (var chunk in chunks)
            {
                await Task.Yield();
                yield return chunk;
            }
        }

        public Task<OpenAiModels.ChatCompletionResponse?> CompleteAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            CancellationToken ct)
            => Task.FromResult<OpenAiModels.ChatCompletionResponse?>(null);
    }

    private sealed class SingleInspectionAssetService(Guid assetId) : IVideoVisualAssetService
    {
        public IReadOnlyList<DatasourceDescriptor> ListChartDatasources() => [];

        public Task<VisualAssetOperationResult> GenerateChartAsync(Guid userId, Guid projectId, GenerateVideoChartRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> GenerateDiagramAsync(Guid userId, Guid projectId, GenerateVideoDiagramRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> GenerateImageAsync(Guid userId, Guid projectId, GenerateVideoImageRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<VideoTemplateSummaryDto>> ListTemplatesAsync(Guid userId, string? search = null, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> RenderTemplateAsync(Guid userId, Guid projectId, RenderVideoTemplateRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> ImportImageFromUrlAsync(Guid userId, Guid projectId, ImportVideoImageRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> UploadImageAsync(Guid userId, Guid projectId, UploadVideoImageCommand command, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> RenderCodeBlockAsync(Guid userId, Guid projectId, RenderVideoCodeBlockRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<LinkMetadataPreviewDto>> PreviewLinkMetadataAsync(string url, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VisualAssetOperationResult> RenderLinkCardAsync(Guid userId, Guid projectId, RenderVideoLinkCardRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoAssetInspectionResult>> InspectAssetAsync(Guid userId, Guid projectId, Guid id, int maxDimension = 512, CancellationToken ct = default)
        {
            var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(1080, 1080, VideoVisualAssetKind.TemplateCard, VideoAspectRatio.Portrait9x16);
            return Task.FromResult(VideoOperationResult<VideoAssetInspectionResult>.Ok(new VideoAssetInspectionResult(
                assetId,
                "Quote Card",
                VideoVisualAssetKind.TemplateCard,
                1080,
                1080,
                "image/png",
                Convert.ToBase64String([137, 80, 78, 71]),
                hint)));
        }

        public Task<VideoAssetDeleteResult> DeleteAssetAsync(Guid userId, Guid projectId, Guid id, CancellationToken ct = default)
            => throw new NotImplementedException();
    }
}
