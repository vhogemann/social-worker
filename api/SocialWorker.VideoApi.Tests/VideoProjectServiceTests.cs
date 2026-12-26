using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class VideoProjectServiceTests
{
    [Fact]
    public async Task ProjectCrudEdlRestoreTriggerRenderAndPackage_WorksEndToEnd()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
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
        var edlValidator = new VideoEdlValidator();
        var edlBuilder = new VideoBaselineEdlBuilder(options);
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);

        var service = new VideoProjectService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance);

        var userId = Guid.NewGuid();
        var createRes = await service.CreateAsync(
            userId,
            new CreateVideoProjectRequest("Q3 Product Demo", "Trim to 5 minutes", VideoAspectRatio.Landscape16x9, VideoFramingMode.Crop, 300, "en", ["Product", "Demo"]));

        Assert.True(createRes.IsSuccess);
        var projectId = createRes.Value!.Id;
        Assert.Equal(["product", "demo"], createRes.Value.Tags);

        var entity = await testDb.Db.VideoProjects.FindAsync(projectId);
        entity!.MarkRawUploaded($"projects/{projectId:D}/raw.mp4");
        entity.ApplyAnalysisResults(20.0, 1920, 1080, 30.0, $"projects/{projectId:D}/audio.wav", $"projects/{projectId:D}/proxy.mp4", "[]", "[]");
        entity.ApplyTranscriptAndInitialEdl(
            $"projects/{projectId:D}/transcript.json",
            "en",
            System.Text.Json.JsonSerializer.Serialize(new VideoEdl
            {
                Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 15 }]
            }),
            1);
        testDb.Db.VideoEdlRevisions.Add(VideoEdlRevision.Create(
            projectId,
            1,
            VideoEdlRevisionAuthor.Baseline,
            "Baseline",
            entity.CurrentEdlJson!,
            15.0));

        await testDb.Db.SaveChangesAsync();

        var edlUpdate = await service.UpdateEdlAsync(userId, projectId, new UpdateEdlRequest(
            new VideoEdl
            {
                Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 2, SourceEnd = 10 }]
            },
            "Tighter intro"));

        Assert.True(edlUpdate.IsSuccess);
        Assert.Equal(2, edlUpdate.Value!.RevisionNumber);
        Assert.Equal(8.0, edlUpdate.Value.EstimatedDurationSeconds);

        var restore = await service.RestoreRevisionAsync(userId, projectId, 1);
        Assert.True(restore.IsSuccess);
        Assert.Equal(3, restore.Value!.RevisionNumber);
        Assert.Equal(15.0, restore.Value.EstimatedDurationSeconds);

        var render = await service.TriggerRenderAsync(userId, projectId, new TriggerRenderRequest());
        Assert.True(render.IsSuccess);
        Assert.Single(queue.Enqueued);
        Assert.Equal(VideoRenderTaskHandler.TaskTypeName, queue.Enqueued[0].TaskType);

        var detail = await service.GetDetailAsync(userId, projectId);
        Assert.True(detail.IsSuccess);
        Assert.Contains("sig=", detail.Value!.SignedProxyUrl);
        Assert.Equal(3, detail.Value.Revisions.Count);

        var pkg = await service.GetPackageInternalAsync(projectId);
        Assert.True(pkg.IsSuccess);
        Assert.Equal("Q3 Product Demo", pkg.Value!.Title);
        Assert.Equal(["product", "demo"], pkg.Value.Tags);
    }

    [Fact]
    public async Task RebuildBaselineEdlAsync_UsesWordGapSilenceDetectionToProduceNewRevision()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            WordGapMinSilenceSeconds = 0.55
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, options);
        var edlValidator = new VideoEdlValidator();
        var edlBuilder = new VideoBaselineEdlBuilder(options);
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);

        var service = new VideoProjectService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Word Gap Rebuild");
        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, System.Text.Json.JsonSerializer.Serialize(
            new Features.Edl.Models.TranscriptDocumentDto(
                transcriptRel,
                "pt",
                12.0,
                "Oi tudo bem agora",
                [
                    new Features.Edl.Models.TranscriptSegmentDto(
                        0,
                        0.2,
                        10.0,
                        "Oi tudo bem agora",
                        [
                            new Features.Edl.Models.TranscriptWordDto("Oi", 0.2, 0.7, 0.99),
                            new Features.Edl.Models.TranscriptWordDto("tudo", 0.9, 1.4, 0.99),
                            new Features.Edl.Models.TranscriptWordDto("bem", 4.0, 4.6, 0.99),
                            new Features.Edl.Models.TranscriptWordDto("agora", 4.8, 5.4, 0.99)
                        ])
                ])));

        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(12.0, 1920, 1080, 30.0, "audio.wav", "proxy.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(
            transcriptRel,
            "pt",
            System.Text.Json.JsonSerializer.Serialize(new VideoEdl
            {
                Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 12.0 }]
            }),
            1);
        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoEdlRevisions.Add(VideoEdlRevision.Create(
            project.Id,
            1,
            VideoEdlRevisionAuthor.Baseline,
            "Old uncut",
            project.CurrentEdlJson!,
            12.0));
        await testDb.Db.SaveChangesAsync();

        var rebuilt = await service.RebuildBaselineEdlAsync(userId, project.Id);

        Assert.True(rebuilt.IsSuccess);
        Assert.Equal(2, rebuilt.Value!.RevisionNumber);
        Assert.Equal(2, rebuilt.Value.Edl!.Segments.Count);
        Assert.True(rebuilt.Value.EstimatedDurationSeconds < 4.0);
    }

    [Fact]
    public async Task MultiClipManagement_RenameGuardedDeleteMultiClipRebuildAndEdlOrderedTranscript_Works()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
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
        var edlValidator = new VideoEdlValidator();
        var edlBuilder = new VideoBaselineEdlBuilder(options);
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);

        var service = new VideoProjectService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Narrative Reorder Episode");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Clip One");
        var clip2 = VideoSourceClip.Create(project.Id, 2, "Clip Two");

        var raw1Rel = $"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4";
        var raw2Rel = $"projects/{project.Id:D}/clips/{clip2.Id:D}/raw.mp4";
        var t1Rel = $"projects/{project.Id:D}/clips/{clip1.Id:D}/transcript.json";
        var t2Rel = $"projects/{project.Id:D}/clips/{clip2.Id:D}/transcript.json";

        var fullRaw2 = Path.Combine(workspace.VideosRoot, "projects", project.Id.ToString("D"), "clips", clip2.Id.ToString("D"), "raw.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(fullRaw2)!);
        await File.WriteAllTextAsync(fullRaw2, "clip2-video");

        var fullT1 = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip1.Id.ToString("D"), "transcript.json");
        var fullT2 = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip2.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(fullT1)!);
        Directory.CreateDirectory(Path.GetDirectoryName(fullT2)!);
        await File.WriteAllTextAsync(fullT1, System.Text.Json.JsonSerializer.Serialize(new TranscriptDocumentDto(
            t1Rel, "en", 10.0, "First clip sentence.", [new TranscriptSegmentDto(0, 0.2, 4.0, "First clip sentence.", [])])));
        await File.WriteAllTextAsync(fullT2, System.Text.Json.JsonSerializer.Serialize(new TranscriptDocumentDto(
            t2Rel, "en", 10.0, "Second clip hook.", [new TranscriptSegmentDto(0, 0.2, 4.0, "Second clip hook.", [])])));

        clip1.MarkRawUploaded(raw1Rel);
        clip1.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, $"projects/{project.Id:D}/clips/{clip1.Id:D}/audio.wav", $"projects/{project.Id:D}/clips/{clip1.Id:D}/proxy.mp4", "[]", "[]");
        clip1.MarkReady(t1Rel);

        clip2.MarkRawUploaded(raw2Rel);
        clip2.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, $"projects/{project.Id:D}/clips/{clip2.Id:D}/audio.wav", $"projects/{project.Id:D}/clips/{clip2.Id:D}/proxy.mp4", "[]", "[]");
        clip2.MarkReady(t2Rel);

        var reorderedEdl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", ClipId = clip2.Id, SourceStart = 0.0, SourceEnd = 4.5 },
                new VideoEdlSegment { Id = "seg_02", ClipId = clip1.Id, SourceStart = 0.0, SourceEnd = 4.5 }
            ]
        };
        var edlJson = System.Text.Json.JsonSerializer.Serialize(reorderedEdl, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        project.MarkRawUploaded(raw1Rel);
        project.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, clip1.AudioPath!, clip1.ProxyVideoPath!, "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(t1Rel, "en", edlJson, 1);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.AddRange(clip1, clip2);
        testDb.Db.VideoEdlRevisions.Add(VideoEdlRevision.Create(project.Id, 1, VideoEdlRevisionAuthor.Agent, "Reordered", edlJson, 9.0));
        await testDb.Db.SaveChangesAsync();

        var pkg = await service.GetPackageInternalAsync(project.Id);
        Assert.True(pkg.IsSuccess);
        Assert.StartsWith("Second clip hook.", pkg.Value!.TranscriptText);
        Assert.Contains("First clip sentence.", pkg.Value.TranscriptText);

        var renameRes = await service.RenameClipAsync(userId, project.Id, clip2.Id, new UpdateVideoClipRequest("Hook B-Roll"));
        Assert.True(renameRes.IsSuccess);
        Assert.Equal("Hook B-Roll", renameRes.Value!.Title);

        var blockedDelete = await service.DeleteClipAsync(userId, project.Id, clip2.Id);
        Assert.False(blockedDelete.IsSuccess);
        Assert.Contains("referenced by active EDL segments", blockedDelete.Error);

        var rebuildRes = await service.RebuildBaselineEdlAsync(userId, project.Id);
        Assert.True(rebuildRes.IsSuccess);
        Assert.Equal(2, rebuildRes.Value!.Edl!.Segments.Count);
        Assert.Equal(clip1.Id, rebuildRes.Value.Edl.Segments[0].ClipId);
        Assert.Equal(clip2.Id, rebuildRes.Value.Edl.Segments[1].ClipId);

        var onlyClip1Edl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", ClipId = clip1.Id, SourceStart = 0.0, SourceEnd = 4.5 }]
        };
        var updateRes = await service.UpdateEdlAsync(userId, project.Id, new UpdateEdlRequest(onlyClip1Edl, "Drop clip 2"));
        Assert.True(updateRes.IsSuccess);

        var deleted = await service.DeleteClipAsync(userId, project.Id, clip2.Id);
        Assert.True(deleted.IsSuccess);
        Assert.False(File.Exists(fullRaw2));
        Assert.Null(await testDb.Db.VideoSourceClips.FindAsync(clip2.Id));
    }

    [Fact]
    public async Task BuildSubtitlesSrtAsync_AndGetDetailSignedSubtitlesUrl_UseActiveEdlAndOverrides()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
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
        var service = new VideoProjectService(
            testDb.Db,
            new VideoEdlValidator(),
            new VideoBaselineEdlBuilder(options),
            new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance),
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance,
            new VideoCaptionBuilder());

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Captions Export Demo");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Clip 1");
        var t1Rel = $"projects/{project.Id:D}/clips/{clip1.Id:D}/transcript.json";
        var fullT1 = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip1.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(fullT1)!);
        await File.WriteAllTextAsync(fullT1, System.Text.Json.JsonSerializer.Serialize(new TranscriptDocumentDto(
            t1Rel,
            "en",
            5.0,
            "Export clean SRT",
            [
                new TranscriptSegmentDto(
                    0,
                    0.1,
                    2.5,
                    "Export clean SRT",
                    [
                        new TranscriptWordDto("Export", 0.1, 0.7, 0.99),
                        new TranscriptWordDto("clean", 0.8, 1.3, 0.99),
                        new TranscriptWordDto("SRT", 1.4, 2.2, 0.99)
                    ])
            ])));

        clip1.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(5.0, 1920, 1080, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        clip1.MarkReady(t1Rel);

        var edl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", ClipId = clip1.Id, SourceStart = 0.0, SourceEnd = 4.0 }],
            Captions = new VideoEdlCaptionSettings
            {
                Enabled = true,
                CueOverrides = [new VideoEdlCaptionCueOverride { Index = 0, Text = "Export crisp SRT!" }]
            }
        };
        project.MarkRawUploaded(clip1.RawVideoPath!);
        project.ApplyAnalysisResults(5.0, 1920, 1080, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(t1Rel, "en", System.Text.Json.JsonSerializer.Serialize(edl), 1);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.Add(clip1);
        await testDb.Db.SaveChangesAsync();

        var detail = await service.GetDetailAsync(userId, project.Id);
        Assert.True(detail.IsSuccess);
        Assert.Contains("/subtitles.srt?expires=", detail.Value!.SignedSubtitlesUrl);

        var srtResult = await service.BuildSubtitlesSrtAsync(project.Id);
        Assert.NotNull(srtResult);
        Assert.Equal("Captions Export Demo.srt", srtResult!.Value.FileName);
        Assert.Contains("00:00:00,100 --> 00:00:02,200", srtResult.Value.Content);
        Assert.Contains("Export crisp SRT!", srtResult.Value.Content);
    }

    [Fact]
    public async Task RetryClipIngestAsync_RequeuesFailedClipWithRawFileAndRejectsReadyOrMissing()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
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
        var service = new VideoProjectService(
            testDb.Db,
            new VideoEdlValidator(),
            new VideoBaselineEdlBuilder(options),
            new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance),
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Retry Clip Test");
        var failedClip = VideoSourceClip.Create(project.Id, 1, "Failed Take");
        var readyClip = VideoSourceClip.Create(project.Id, 2, "Ready Take");
        var missingRawClip = VideoSourceClip.Create(project.Id, 3, "Missing Raw");

        var rawRel = $"projects/{project.Id:D}/clips/{failedClip.Id:D}/raw.mp4";
        var fullRaw = Path.Combine(workspace.VideosRoot, "projects", project.Id.ToString("D"), "clips", failedClip.Id.ToString("D"), "raw.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(fullRaw)!);
        await File.WriteAllBytesAsync(fullRaw, [0, 1, 2, 3]);

        failedClip.MarkRawUploaded(rawRel);
        failedClip.MarkFailed("Transcriber connection refused");
        project.MarkFailed("Transcriber connection refused");

        readyClip.MarkRawUploaded($"projects/{project.Id:D}/clips/{readyClip.Id:D}/raw.mp4");
        readyClip.MarkReady($"projects/{project.Id:D}/clips/{readyClip.Id:D}/transcript.json");

        missingRawClip.MarkRawUploaded($"projects/{project.Id:D}/clips/{missingRawClip.Id:D}/gone.mp4");
        missingRawClip.MarkFailed("Ingest failed");

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.AddRange(failedClip, readyClip, missingRawClip);
        await testDb.Db.SaveChangesAsync();

        var readyRejected = await service.RetryClipIngestAsync(userId, project.Id, readyClip.Id);
        Assert.False(readyRejected.IsSuccess);
        Assert.Contains("Only failed clips", readyRejected.Error);

        var missingRejected = await service.RetryClipIngestAsync(userId, project.Id, missingRawClip.Id);
        Assert.False(missingRejected.IsSuccess);
        Assert.Contains("no longer available", missingRejected.Error);

        var retried = await service.RetryClipIngestAsync(userId, project.Id, failedClip.Id);
        Assert.True(retried.IsSuccess);
        Assert.Equal(VideoSourceClipStatus.Ingesting, retried.Value!.Status);
        Assert.Equal(VideoProjectStatus.Ingesting, project.Status);
        Assert.Single(queue.Enqueued);
        Assert.Equal(VideoIngestTaskHandler.TaskTypeName, queue.Enqueued[0].TaskType);
    }

    [Fact]
    public async Task MetadataUpdateAndRegenerate_SupportsPrimaryAndSecondaryVersionsIndependently()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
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
        var edlValidator = new VideoEdlValidator();
        var edlBuilder = new VideoBaselineEdlBuilder(options);
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);
        var versionService = new VideoVersionService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            new VideoVersionEdlDeriver(),
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoVersionService>.Instance);

        var generator = new StubMetadataGenerator();
        var service = new VideoProjectService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance,
            captionBuilder: null,
            versionService: versionService,
            metadataGenerator: generator);

        var userId = Guid.NewGuid();
        var created = await service.CreateAsync(userId, new CreateVideoProjectRequest(
            "Initial Episode",
            Description: "Initial description"));
        Assert.True(created.IsSuccess);
        Assert.Equal("Initial description", created.Value!.Description);

        var projectId = created.Value.Id;

        var missingTranscriptRes = await service.RegenerateMetadataAsync(
            userId,
            projectId,
            null,
            new RegenerateVideoMetadataRequest());
        Assert.False(missingTranscriptRes.IsSuccess);
        Assert.Contains("Transcript is not available", missingTranscriptRes.Error);

        var transcriptRel = $"projects/{projectId:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", projectId.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, System.Text.Json.JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            45.0,
            "Deep dive into caching strategies.",
            [new TranscriptSegmentDto(0, 0.0, 30.0, "Deep dive into caching strategies.", [])])));

        var projectEntity = await testDb.Db.VideoProjects.FindAsync(projectId);
        projectEntity!.MarkRawUploaded($"projects/{projectId:D}/raw.mp4");
        projectEntity.ApplyAnalysisResults(45.0, 1920, 1080, 30.0, "a.wav", "p.mp4", "[]", "[]");
        projectEntity.ApplyTranscriptAndInitialEdl(
            transcriptRel,
            "en",
            System.Text.Json.JsonSerializer.Serialize(new VideoEdl
            {
                Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 30 }]
            }),
            1);
        var primaryEntity = await testDb.Db.VideoProjectVersions.FindAsync(projectId);
        primaryEntity!.ApplyEdlRevision(projectEntity.CurrentEdlJson!, 1);
        await testDb.Db.SaveChangesAsync();

        var shortRes = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Caching Short",
            Kind: VideoVersionKind.Short,
            Description: "Short initial description",
            SegmentIds: ["seg_01"]));
        Assert.True(shortRes.IsSuccess);
        var shortId = shortRes.Value!.Id;

        generator.NextResult = new GeneratedVideoMetadata("AI Main Title", "AI Main Description");
        var regenMain = await service.RegenerateMetadataAsync(
            userId,
            projectId,
            null,
            new RegenerateVideoMetadataRequest(Instructions: "Highlight Redis"));
        Assert.True(regenMain.IsSuccess);
        Assert.Equal("AI Main Title", regenMain.Value!.Title);
        Assert.Equal("AI Main Description", regenMain.Value.Description);
        Assert.True(regenMain.Value.IsPrimary);

        var detailAfterMain = await service.GetDetailAsync(userId, projectId);
        Assert.Equal("AI Main Title", detailAfterMain.Value!.Project.Title);
        Assert.Equal("AI Main Description", detailAfterMain.Value.Project.Description);
        var mainVerDto = Assert.Single(detailAfterMain.Value.Versions!, v => v.IsPrimary);
        Assert.Equal("Main Edit", mainVerDto.Title);
        Assert.Equal("AI Main Description", mainVerDto.Description);

        generator.NextResult = new GeneratedVideoMetadata("AI Short Hook", "AI Short Description");
        var regenShort = await service.RegenerateMetadataAsync(
            userId,
            projectId,
            shortId,
            new RegenerateVideoMetadataRequest());
        Assert.True(regenShort.IsSuccess);
        Assert.Equal("AI Short Hook", regenShort.Value!.Title);
        Assert.Equal("AI Short Description", regenShort.Value.Description);
        Assert.False(regenShort.Value.IsPrimary);

        var detailAfterShort = await service.GetDetailAsync(userId, projectId, shortId);
        Assert.Equal("AI Main Title", detailAfterShort.Value!.Project.Title);
        Assert.Equal("AI Main Description", detailAfterShort.Value.Project.Description);
        var shortPkg = await service.GetPackageInternalAsync(projectId, shortId);
        Assert.Equal("AI Short Description", shortPkg.Value!.Description);

        var cleared = await service.UpdateMetadataAsync(userId, projectId, new UpdateVideoProjectRequest(
            Title: "Manual Title",
            Description: ""));
        Assert.True(cleared.IsSuccess);
        Assert.Equal("Manual Title", cleared.Value!.Title);
        Assert.Null(cleared.Value.Description);
    }

    private sealed class StubMetadataGenerator : IVideoMetadataGenerator
    {
        public GeneratedVideoMetadata? NextResult { get; set; }

        public Task<GeneratedVideoMetadata?> GenerateAsync(VideoMetadataGenerationContext context, CancellationToken ct = default)
            => Task.FromResult(NextResult);
    }
}
