using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class VideoPipelineHandlersTests
{
    [Fact]
    public async Task VideoIngestTaskHandler_AnalyzesTranscribesAndSavesBaselineRevision()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Weekly Recap");
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            18.0,
            "Hello world",
            [
                new TranscriptSegmentDto(0, 0.4, 8.0, "Hello world", [])
            ])));

        var fakeEngine = new FakeVideoEngineClient
        {
            AnalyzeResponse = new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(18.0, 1920, 1080, 30.0, 0, true, "h264", 4_000_000),
                $"projects/{project.Id:D}/audio.wav",
                $"projects/{project.Id:D}/proxy.mp4",
                [new SilenceIntervalDto(8.5, 11.0, 2.5)],
                [0.2, 0.8, 0.1])
        };
        var fakeTranscriber = new FakeTranscriberClient
        {
            Response = new TranscriberFileResponse("success", transcriptRel, 18.0, "en", null)
        };

        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            fakeEngine,
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance);

        var ctx = new FakeTaskExecutionContext();
        var result = await handler.ExecuteAsync(new VideoIngestTaskPayload(project.Id), ctx, CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        Assert.True(ctx.ExtendLockCount >= 1);

        var reloaded = await testDb.Db.VideoProjects
            .Include(p => p.EdlRevisions)
            .FirstAsync(p => p.Id == project.Id);

        Assert.Equal(VideoProjectStatus.ReadyForReview, reloaded.Status);
        Assert.Equal(18.0, reloaded.SourceDurationSeconds);
        Assert.Equal($"projects/{project.Id:D}/proxy.mp4", reloaded.ProxyVideoPath);
        Assert.Equal(1, reloaded.CurrentEdlRevision);
        Assert.Single(reloaded.EdlRevisions);
        Assert.NotNull(reloaded.CurrentEdlJson);
    }

    [Fact]
    public async Task VideoRenderTaskHandler_ResolvesAssetsAndEnqueuesWorkflowVideoReady()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        var queue = new FakeBackgroundTaskQueue();
        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Launch Update");
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(30.0, 1920, 1080, 30.0, "audio.wav", "proxy.mp4", "[]", "[]");

        var asset = VideoVisualAsset.Create(
            project.Id,
            VideoVisualAssetKind.Chart,
            "Revenue Chart",
            $"projects/{project.Id:D}/assets/chart.png",
            1920,
            1080);

        var edl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 12.0 }
            ],
            Overlays =
            [
                new VideoEdlOverlay
                {
                    Id = "ov_01",
                    MediaAssetId = asset.Id,
                    TimelineStart = 2.0,
                    TimelineEnd = 6.0,
                    Layout = "fullscreen"
                }
            ]
        };

        project.ApplyTranscriptAndInitialEdl("transcript.json", "en", JsonSerializer.Serialize(edl), 1);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoVisualAssets.Add(asset);
        await testDb.Db.SaveChangesAsync();

        var fakeEngine = new FakeVideoEngineClient
        {
            RenderStatuses = new Queue<VideoEngineRenderStatusResponse>(
            [
                new VideoEngineRenderStatusResponse("job_1", "running", 45, "h264_nvenc", null, null, null),
                new VideoEngineRenderStatusResponse("job_1", "completed", 100, "h264_nvenc", $"projects/{project.Id:D}/output.mp4", 12.0, null)
            ])
        };

        var handler = new VideoRenderTaskHandler(
            testDb.Db,
            fakeEngine,
            new VideoEdlValidator(),
            queue,
            NullLogger<VideoRenderTaskHandler>.Instance);

        var result = await handler.ExecuteAsync(new VideoRenderTaskPayload(project.Id), new FakeTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        Assert.NotNull(fakeEngine.LastRenderRequest);
        Assert.Equal(asset.FilePath, fakeEngine.LastRenderRequest!.Edl.Overlays[0].FilePath);

        var reloaded = await testDb.Db.VideoProjects.FindAsync(project.Id);
        Assert.Equal(VideoProjectStatus.Rendered, reloaded!.Status);
        Assert.Equal(100, reloaded.RenderProgressPercent);
        Assert.Equal($"projects/{project.Id:D}/output.mp4", reloaded.OutputVideoPath);

        Assert.Single(queue.Enqueued);
        Assert.Equal(VideoRenderTaskHandler.WorkflowVideoReadyTaskType, queue.Enqueued[0].TaskType);
    }

    [Theory]
    [InlineData(1080, 1920, VideoAspectRatio.Auto, VideoAspectRatio.Portrait9x16, "9:16")]
    [InlineData(1920, 1080, VideoAspectRatio.Auto, VideoAspectRatio.Landscape16x9, "16:9")]
    [InlineData(1080, 1920, VideoAspectRatio.Landscape16x9, VideoAspectRatio.Landscape16x9, "16:9")]
    public async Task VideoIngestTaskHandler_ResolvesAutoAspectRatioFromProbeAndPreservesExplicitChoice(
        int width,
        int height,
        VideoAspectRatio initialAspect,
        VideoAspectRatio expectedAspect,
        string expectedEdlAspect)
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Aspect Test", aspectRatio: initialAspect);
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            10.0,
            "Quick intro",
            [new TranscriptSegmentDto(0, 0.2, 5.0, "Quick intro", [])])));

        var fakeEngine = new FakeVideoEngineClient
        {
            AnalyzeResponse = new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(10.0, width, height, 30.0, 0, true, "h264", 4_000_000),
                $"projects/{project.Id:D}/audio.wav",
                $"projects/{project.Id:D}/proxy.mp4",
                [],
                [])
        };
        var fakeTranscriber = new FakeTranscriberClient
        {
            Response = new TranscriberFileResponse("success", transcriptRel, 10.0, "en", null)
        };

        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            fakeEngine,
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance);

        var result = await handler.ExecuteAsync(new VideoIngestTaskPayload(project.Id), new FakeTaskExecutionContext(), CancellationToken.None);
        Assert.Equal(TaskOutcome.Success, result.Outcome);

        var reloaded = await testDb.Db.VideoProjects.FirstAsync(p => p.Id == project.Id);
        Assert.Equal(expectedAspect, reloaded.AspectRatio);

        var edl = JsonSerializer.Deserialize<VideoEdl>(reloaded.CurrentEdlJson!, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(expectedEdlAspect, edl!.AspectRatio);

        if (width < height)
        {
            reloaded.UpdateMetadata(null, null, VideoAspectRatio.Auto, null, null, null, null);
            Assert.Equal(VideoAspectRatio.Portrait9x16, reloaded.AspectRatio);
        }
    }

    [Fact]
    public async Task VideoIngestTaskHandler_AppendsSecondClipSegmentsAsNewRevisionAndPreservesOverlays()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Two Clip Project");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Main Intro");
        clip1.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(12.0, 1920, 1080, 30.0, $"projects/{project.Id:D}/clips/{clip1.Id:D}/audio.wav", $"projects/{project.Id:D}/clips/{clip1.Id:D}/proxy.mp4", "[]", "[]");
        clip1.MarkReady($"projects/{project.Id:D}/clips/{clip1.Id:D}/transcript.json");

        var asset = VideoVisualAsset.Create(project.Id, VideoVisualAssetKind.Chart, "Stats", $"projects/{project.Id:D}/assets/stats.png", 800, 450);
        var initialEdl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", ClipId = clip1.Id, SourceStart = 0.0, SourceEnd = 10.0 }
            ],
            Overlays =
            [
                new VideoEdlOverlay { Id = "ov_01", MediaAssetId = asset.Id, TimelineStart = 1.0, TimelineEnd = 4.0, Layout = "fullscreen" }
            ]
        };
        var initialEdlJson = JsonSerializer.Serialize(initialEdl, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        project.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(12.0, 1920, 1080, 30.0, clip1.AudioPath!, clip1.ProxyVideoPath!, "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(clip1.TranscriptPath!, "en", initialEdlJson, 1);

        var clip2 = VideoSourceClip.Create(project.Id, 2, "Extra Point");
        clip2.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip2.Id:D}/raw.mov");

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.AddRange(clip1, clip2);
        testDb.Db.VideoVisualAssets.Add(asset);
        testDb.Db.VideoEdlRevisions.Add(VideoEdlRevision.Create(project.Id, 1, VideoEdlRevisionAuthor.Baseline, "Baseline", initialEdlJson, 10.0));
        await testDb.Db.SaveChangesAsync();

        var clip2TranscriptRel = $"projects/{project.Id:D}/clips/{clip2.Id:D}/transcript.json";
        var clip2TranscriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip2.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(clip2TranscriptFull)!);
        await File.WriteAllTextAsync(clip2TranscriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            clip2TranscriptRel,
            "en",
            8.0,
            "One more tip to remember.",
            [new TranscriptSegmentDto(0, 0.2, 6.0, "One more tip to remember.", [])])));

        var fakeEngine = new FakeVideoEngineClient
        {
            AnalyzeResponse = new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(8.0, 1920, 1080, 30.0, 0, true, "h264", 4_000_000),
                $"projects/{project.Id:D}/clips/{clip2.Id:D}/audio.wav",
                $"projects/{project.Id:D}/clips/{clip2.Id:D}/proxy.mp4",
                [],
                [0.4, 0.6])
        };
        var fakeTranscriber = new FakeTranscriberClient
        {
            Response = new TranscriberFileResponse("success", clip2TranscriptRel, 8.0, "en", null)
        };

        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            fakeEngine,
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance);

        var result = await handler.ExecuteAsync(new VideoIngestTaskPayload(project.Id, clip2.Id), new FakeTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);

        var reloaded = await testDb.Db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.EdlRevisions)
            .FirstAsync(p => p.Id == project.Id);

        var reloadedClip2 = reloaded.SourceClips.Single(c => c.Id == clip2.Id);
        Assert.Equal(VideoSourceClipStatus.Ready, reloadedClip2.Status);
        Assert.Equal(VideoProjectStatus.ReadyForReview, reloaded.Status);
        Assert.Equal(2, reloaded.CurrentEdlRevision);

        var rev2 = reloaded.EdlRevisions.Single(r => r.RevisionNumber == 2);
        Assert.StartsWith("Added Clip 2", rev2.Summary);

        var updatedEdl = JsonSerializer.Deserialize<VideoEdl>(reloaded.CurrentEdlJson!, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(updatedEdl);
        Assert.Single(updatedEdl!.Overlays);
        Assert.Equal("ov_01", updatedEdl.Overlays[0].Id);
        Assert.Contains(updatedEdl.Segments, s => s.ClipId == clip1.Id);
        Assert.Contains(updatedEdl.Segments, s => s.ClipId == clip2.Id);
    }

    [Fact]
    public async Task VideoIngestTaskHandler_AdditionalClip_UpdatesPrimaryOnlyWithoutTouchingDerivedVersions()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Multi Version Ingest");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Clip 1");
        clip1.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, $"projects/{project.Id:D}/clips/{clip1.Id:D}/audio.wav", $"projects/{project.Id:D}/clips/{clip1.Id:D}/proxy.mp4", "[]", "[]");
        clip1.MarkReady($"projects/{project.Id:D}/clips/{clip1.Id:D}/transcript.json");

        var initialEdl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", ClipId = clip1.Id, SourceStart = 0.0, SourceEnd = 8.0 }]
        };
        var initialEdlJson = JsonSerializer.Serialize(initialEdl, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        project.MarkRawUploaded(clip1.RawVideoPath!);
        project.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, clip1.AudioPath!, clip1.ProxyVideoPath!, "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(clip1.TranscriptPath!, "en", initialEdlJson, 1);

        var primary = VideoProjectVersion.CreatePrimaryFromProject(project);
        var derived = VideoProjectVersion.Create(
            project.Id,
            versionIndex: 2,
            title: "Derived Short",
            kind: VideoVersionKind.Short,
            aspectRatio: VideoAspectRatio.Portrait9x16,
            framingMode: VideoFramingMode.Crop,
            targetDurationSeconds: 30,
            sourceVersionId: primary.Id,
            sourceEdlRevision: 1);
        derived.ApplyEdlRevision(initialEdlJson, 1);

        var clip2 = VideoSourceClip.Create(project.Id, 2, "Clip 2");
        clip2.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip2.Id:D}/raw.mp4");

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoProjectVersions.AddRange(primary, derived);
        testDb.Db.VideoSourceClips.AddRange(clip1, clip2);
        testDb.Db.VideoEdlRevisions.AddRange(
            VideoEdlRevision.Create(project.Id, 1, VideoEdlRevisionAuthor.Baseline, "Baseline", initialEdlJson, 8.0, primary.Id),
            VideoEdlRevision.Create(project.Id, 1, VideoEdlRevisionAuthor.User, "Derived", initialEdlJson, 8.0, derived.Id));
        await testDb.Db.SaveChangesAsync();

        var clip2TranscriptRel = $"projects/{project.Id:D}/clips/{clip2.Id:D}/transcript.json";
        var clip2TranscriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip2.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(clip2TranscriptFull)!);
        await File.WriteAllTextAsync(clip2TranscriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            clip2TranscriptRel,
            "en",
            6.0,
            "Bonus segment content.",
            [new TranscriptSegmentDto(0, 0.2, 5.0, "Bonus segment content.", [])])));

        var fakeEngine = new FakeVideoEngineClient
        {
            AnalyzeResponse = new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(6.0, 1920, 1080, 30.0, 0, true, "h264", 4_000_000),
                $"projects/{project.Id:D}/clips/{clip2.Id:D}/audio.wav",
                $"projects/{project.Id:D}/clips/{clip2.Id:D}/proxy.mp4",
                [],
                [])
        };
        var fakeTranscriber = new FakeTranscriberClient
        {
            Response = new TranscriberFileResponse("success", clip2TranscriptRel, 6.0, "en", null)
        };

        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            fakeEngine,
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance);

        var result = await handler.ExecuteAsync(new VideoIngestTaskPayload(project.Id, clip2.Id), new FakeTaskExecutionContext(), CancellationToken.None);
        Assert.Equal(TaskOutcome.Success, result.Outcome);

        var reloadedPrimary = await testDb.Db.VideoProjectVersions.FirstAsync(v => v.Id == primary.Id);
        var reloadedDerived = await testDb.Db.VideoProjectVersions.FirstAsync(v => v.Id == derived.Id);

        Assert.Equal(2, reloadedPrimary.CurrentEdlRevision);
        var primaryEdl = JsonSerializer.Deserialize<VideoEdl>(reloadedPrimary.CurrentEdlJson!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Contains(primaryEdl.Segments, s => s.ClipId == clip2.Id);

        Assert.Equal(1, reloadedDerived.CurrentEdlRevision);
        var derivedEdl = JsonSerializer.Deserialize<VideoEdl>(reloadedDerived.CurrentEdlJson!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.DoesNotContain(derivedEdl.Segments, s => s.ClipId == clip2.Id);
    }

    [Fact]
    public async Task VideoRenderTaskHandler_NonPrimaryVersion_WritesVersionedOutputAndSrtAndDedupsWorkflowReady()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var queue = new FakeBackgroundTaskQueue();
        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Multi Version Render");

        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            12.0,
            "Fast intro hook right here.",
            [new TranscriptSegmentDto(0, 0.0, 4.0, "Fast intro hook right here.", [])])));

        var mainEdlJson = JsonSerializer.Serialize(new VideoEdl
        {
            AspectRatio = "16:9",
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 10.0 }]
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var shortEdlJson = JsonSerializer.Serialize(new VideoEdl
        {
            AspectRatio = "9:16",
            FramingMode = "crop",
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 4.0 }],
            Captions = new VideoEdlCaptionSettings { Enabled = true, Style = "word_highlight", Position = "bottom", MaxWordsPerCue = 3 }
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(12.0, 1920, 1080, 30.0, "a.wav", "p.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(transcriptRel, "en", mainEdlJson, 1);

        var primary = VideoProjectVersion.CreatePrimaryFromProject(project);
        var primaryOutputRel = $"projects/{project.Id:D}/versions/{primary.Id:D}/output.mp4";
        primary.MarkRendered(primaryOutputRel, 10.0, 1, "libx264");

        var shortVersion = VideoProjectVersion.Create(
            project.Id,
            versionIndex: 2,
            title: "Hook Short",
            kind: VideoVersionKind.Short,
            aspectRatio: VideoAspectRatio.Portrait9x16,
            framingMode: VideoFramingMode.Crop,
            targetDurationSeconds: 30,
            sourceVersionId: primary.Id,
            sourceEdlRevision: 1);
        shortVersion.ApplyEdlRevision(shortEdlJson, 2);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoProjectVersions.AddRange(primary, shortVersion);
        testDb.Db.VideoEdlRevisions.Add(VideoEdlRevision.Create(project.Id, 2, VideoEdlRevisionAuthor.User, "Short cut", shortEdlJson, 4.0, shortVersion.Id));
        await testDb.Db.SaveChangesAsync();

        var expectedShortOutRel = $"projects/{project.Id:D}/versions/{shortVersion.Id:D}/output.mp4";
        var fakeEngine = new FakeVideoEngineClient
        {
            RenderStatuses = new Queue<VideoEngineRenderStatusResponse>(
            [
                new VideoEngineRenderStatusResponse("job_short", "completed", 100, "libx264", expectedShortOutRel, 4.0, null)
            ])
        };

        var handler = new VideoRenderTaskHandler(
            testDb.Db,
            fakeEngine,
            new VideoEdlValidator(),
            queue,
            NullLogger<VideoRenderTaskHandler>.Instance,
            packageBuilder: new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance),
            captionBuilder: new VideoCaptionBuilder(),
            studioOptions: options);

        var result = await handler.ExecuteAsync(
            new VideoRenderTaskPayload(project.Id, RevisionNumber: 2, VersionId: shortVersion.Id),
            new FakeTaskExecutionContext(),
            CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        Assert.NotNull(fakeEngine.LastRenderRequest);
        Assert.Equal(expectedShortOutRel, fakeEngine.LastRenderRequest!.OutputFilePath);

        var shortSrtFull = Path.Combine(workspace.VideosRoot, "projects", project.Id.ToString("D"), "versions", shortVersion.Id.ToString("D"), "output.srt");
        Assert.True(File.Exists(shortSrtFull));

        var reloadedPrimary = await testDb.Db.VideoProjectVersions.FirstAsync(v => v.Id == primary.Id);
        var reloadedShort = await testDb.Db.VideoProjectVersions.FirstAsync(v => v.Id == shortVersion.Id);
        Assert.Equal(primaryOutputRel, reloadedPrimary.OutputVideoPath);
        Assert.Equal(expectedShortOutRel, reloadedShort.OutputVideoPath);
        Assert.Equal(2, reloadedShort.RenderedEdlRevision);

        var readyJob = Assert.Single(queue.Enqueued, e => e.TaskType == VideoRenderTaskHandler.WorkflowVideoReadyTaskType);
        Assert.Equal($"{VideoRenderTaskHandler.WorkflowVideoReadyTaskType}:{project.Id:D}:{shortVersion.Id:D}", readyJob.Options?.DeduplicationKey);
        var readyPayload = Assert.IsType<WorkflowVideoReadyPayload>(readyJob.Payload);
        Assert.Equal(shortVersion.Id, readyPayload.VersionId);
        Assert.Equal("Hook Short", readyPayload.VersionTitle);
        Assert.Equal("Portrait9x16", readyPayload.AspectRatio);
        Assert.Equal("Short", readyPayload.VersionKind);
        Assert.False(readyPayload.IsPrimary);
    }

    [Fact]
    public async Task VideoRenderTaskHandler_PopulatesSourceClipsMapForMultiClipEdl()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        var queue = new FakeBackgroundTaskQueue();
        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Multi Clip Render");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Clip 1");
        clip1.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        clip1.MarkReady("t1.json");

        var clip2 = VideoSourceClip.Create(project.Id, 2, "Clip 2");
        clip2.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip2.Id:D}/raw.mov");
        clip2.ApplyAnalysisResults(8.0, 1080, 1920, 30.0, "a2.wav", "p2.mp4", "[]", "[]");
        clip2.MarkReady("t2.json");

        var edl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 4.0 },
                new VideoEdlSegment { Id = "seg_02", ClipId = clip2.Id, SourceStart = 1.0, SourceEnd = 5.0, FramingMode = "blur_pad" }
            ]
        };

        project.MarkRawUploaded(clip1.RawVideoPath!);
        project.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl("t1.json", "en", JsonSerializer.Serialize(edl), 1);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.AddRange(clip1, clip2);
        await testDb.Db.SaveChangesAsync();

        var fakeEngine = new FakeVideoEngineClient
        {
            RenderStatuses = new Queue<VideoEngineRenderStatusResponse>(
            [
                new VideoEngineRenderStatusResponse("job_mc", "completed", 100, "h264_nvenc", $"projects/{project.Id:D}/output.mp4", 8.0, null)
            ])
        };

        var handler = new VideoRenderTaskHandler(
            testDb.Db,
            fakeEngine,
            new VideoEdlValidator(),
            queue,
            NullLogger<VideoRenderTaskHandler>.Instance);

        var result = await handler.ExecuteAsync(new VideoRenderTaskPayload(project.Id), new FakeTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        Assert.NotNull(fakeEngine.LastRenderRequest);
        Assert.NotNull(fakeEngine.LastRenderRequest!.SourceClips);
        Assert.Equal(clip1.RawVideoPath, fakeEngine.LastRenderRequest.SourceClips![clip1.Id.ToString("D")]);
        Assert.Equal(clip2.RawVideoPath, fakeEngine.LastRenderRequest.SourceClips[clip2.Id.ToString("D")]);
        Assert.Equal(clip1.Id, fakeEngine.LastRenderRequest.Edl.Segments[0].ClipId);
        Assert.Equal(clip2.Id, fakeEngine.LastRenderRequest.Edl.Segments[1].ClipId);
    }

    [Fact]
    public async Task VideoRenderTaskHandler_PopulatesCaptionCuesAndWritesSrt_WhenCaptionsEnabled()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var queue = new FakeBackgroundTaskQueue();
        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Captioned Episode");
        var clip1 = VideoSourceClip.Create(project.Id, 1, "Clip 1");
        var transcriptRel = $"projects/{project.Id:D}/clips/{clip1.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "clips", clip1.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            6.0,
            "Captions make videos clear.",
            [
                new TranscriptSegmentDto(
                    0,
                    0.2,
                    2.6,
                    "Captions make videos clear.",
                    [
                        new TranscriptWordDto("Captions", 0.2, 0.7, 0.99),
                        new TranscriptWordDto("make", 0.8, 1.1, 0.99),
                        new TranscriptWordDto("videos", 1.2, 1.7, 0.99),
                        new TranscriptWordDto("clear.", 1.8, 2.5, 0.99)
                    ])
            ])));

        clip1.MarkRawUploaded($"projects/{project.Id:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(6.0, 1080, 1920, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        clip1.MarkReady(transcriptRel);

        var edl = new VideoEdl
        {
            AspectRatio = "9:16",
            Segments = [new VideoEdlSegment { Id = "seg_01", ClipId = clip1.Id, SourceStart = 0.0, SourceEnd = 4.0 }],
            Captions = new VideoEdlCaptionSettings { Enabled = true, Style = "word_highlight", MaxWordsPerCue = 4 }
        };

        project.MarkRawUploaded(clip1.RawVideoPath!);
        project.ApplyAnalysisResults(6.0, 1080, 1920, 30.0, "a1.wav", "p1.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl(transcriptRel, "en", JsonSerializer.Serialize(edl), 1);

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoSourceClips.Add(clip1);
        await testDb.Db.SaveChangesAsync();

        var fakeEngine = new FakeVideoEngineClient
        {
            RenderStatuses = new Queue<VideoEngineRenderStatusResponse>(
            [
                new VideoEngineRenderStatusResponse("job_cap", "completed", 100, "h264_nvenc", $"projects/{project.Id:D}/output.mp4", 4.0, null)
            ])
        };

        var handler = new VideoRenderTaskHandler(
            testDb.Db,
            fakeEngine,
            new VideoEdlValidator(),
            queue,
            NullLogger<VideoRenderTaskHandler>.Instance,
            new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance),
            new VideoCaptionBuilder(),
            options);

        var result = await handler.ExecuteAsync(new VideoRenderTaskPayload(project.Id), new FakeTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        Assert.NotNull(fakeEngine.LastRenderRequest);
        Assert.NotNull(fakeEngine.LastRenderRequest!.CaptionCues);
        Assert.Single(fakeEngine.LastRenderRequest.CaptionCues!);
        Assert.Equal("Captions make videos clear.", fakeEngine.LastRenderRequest.CaptionCues![0].Text);

        var srtFull = Path.Combine(workspace.VideosRoot, "projects", project.Id.ToString("D"), "versions", project.Id.ToString("D"), "output.srt");
        Assert.True(File.Exists(srtFull));
        var srtContent = await File.ReadAllTextAsync(srtFull);
        Assert.Contains("Captions make videos clear.", srtContent);
    }

    [Theory]
    [InlineData("Untitled Video", "Auto-Generated Episode Title")]
    [InlineData("Custom User Title", "Custom User Title")]
    public async Task VideoIngestTaskHandler_AutoGeneratesTitleWhenPlaceholderAndAlwaysGeneratesDescription(
        string initialTitle,
        string expectedTitle)
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var project = VideoProject.Create(Guid.NewGuid(), initialTitle);
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            15.0,
            "Today we benchmark local LLMs.",
            [new TranscriptSegmentDto(0, 0.2, 8.0, "Today we benchmark local LLMs.", [])])));

        var fakeEngine = new FakeVideoEngineClient
        {
            AnalyzeResponse = new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(15.0, 1920, 1080, 30.0, 0, true, "h264", 4_000_000),
                $"projects/{project.Id:D}/audio.wav",
                $"projects/{project.Id:D}/proxy.mp4",
                [],
                [])
        };
        var fakeTranscriber = new FakeTranscriberClient
        {
            Response = new TranscriberFileResponse("success", transcriptRel, 15.0, "en", null)
        };
        var fakeGenerator = new FakeMetadataGenerator
        {
            Result = new GeneratedVideoMetadata("Auto-Generated Episode Title", "Summary of local LLM benchmarks.\n\n- Key benchmark results")
        };

        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            fakeEngine,
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance,
            fakeGenerator);

        var result = await handler.ExecuteAsync(new VideoIngestTaskPayload(project.Id), new FakeTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        Assert.Equal(1, fakeGenerator.CallCount);

        var reloaded = await testDb.Db.VideoProjects
            .Include(p => p.Versions)
            .FirstAsync(p => p.Id == project.Id);

        Assert.Equal(expectedTitle, reloaded.Title);
        Assert.Equal("Summary of local LLM benchmarks.\n\n- Key benchmark results", reloaded.Description);
        var primary = Assert.Single(reloaded.Versions, v => v.IsPrimary);
        Assert.Equal("Main Edit", primary.Title);
        Assert.Equal(reloaded.Description, primary.Description);
    }

    [Fact]
    public async Task VideoIngestTaskHandler_DoesNotFailIngest_WhenMetadataGeneratorThrows()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var project = VideoProject.Create(Guid.NewGuid(), "");
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var transcriptRel = $"projects/{project.Id:D}/transcript.json";
        var transcriptFull = Path.Combine(workspace.TranscriptsRoot, "projects", project.Id.ToString("D"), "transcript.json");
        Directory.CreateDirectory(Path.GetDirectoryName(transcriptFull)!);
        await File.WriteAllTextAsync(transcriptFull, JsonSerializer.Serialize(new TranscriptDocumentDto(
            transcriptRel,
            "en",
            10.0,
            "Quick update.",
            [new TranscriptSegmentDto(0, 0.0, 4.0, "Quick update.", [])])));

        var fakeEngine = new FakeVideoEngineClient
        {
            AnalyzeResponse = new VideoEngineAnalyzeResponse(
                new VideoEngineProbeResponse(10.0, 1920, 1080, 30.0, 0, true, "h264", 4_000_000),
                $"projects/{project.Id:D}/audio.wav",
                $"projects/{project.Id:D}/proxy.mp4",
                [],
                [])
        };
        var fakeTranscriber = new FakeTranscriberClient
        {
            Response = new TranscriberFileResponse("success", transcriptRel, 10.0, "en", null)
        };
        var failingGenerator = new FakeMetadataGenerator
        {
            ExceptionToThrow = new InvalidOperationException("LLM provider unreachable")
        };

        var handler = new VideoIngestTaskHandler(
            testDb.Db,
            fakeEngine,
            fakeTranscriber,
            new VideoBaselineEdlBuilder(options),
            new VideoEdlValidator(),
            options,
            NullLogger<VideoIngestTaskHandler>.Instance,
            failingGenerator);

        var result = await handler.ExecuteAsync(new VideoIngestTaskPayload(project.Id), new FakeTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, result.Outcome);
        var reloaded = await testDb.Db.VideoProjects.FirstAsync(p => p.Id == project.Id);
        Assert.Equal(VideoProjectStatus.ReadyForReview, reloaded.Status);
        Assert.Equal(VideoProject.DefaultUntitledTitle, reloaded.Title);
        Assert.Null(reloaded.Description);
    }

    private sealed class FakeVideoEngineClient : IVideoEngineClient
    {
        public VideoEngineAnalyzeResponse? AnalyzeResponse { get; init; }
        public Queue<VideoEngineRenderStatusResponse> RenderStatuses { get; init; } = new();
        public VideoEngineRenderRequest? LastRenderRequest { get; private set; }

        public Task<VideoEngineProbeResponse> ProbeAsync(VideoEngineProbeRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoEngineAnalyzeResponse> AnalyzeAsync(VideoEngineAnalyzeRequest request, CancellationToken ct = default)
            => Task.FromResult(AnalyzeResponse!);

        public Task<VideoEngineRenderStartResponse> StartRenderAsync(VideoEngineRenderRequest request, CancellationToken ct = default)
        {
            LastRenderRequest = request;
            return Task.FromResult(new VideoEngineRenderStartResponse(request.JobId ?? "job_1", "queued", "h264_nvenc"));
        }

        public Task<VideoEngineRenderStatusResponse> GetRenderStatusAsync(string jobId, CancellationToken ct = default)
        {
            return Task.FromResult(RenderStatuses.Dequeue());
        }
    }

    private sealed class FakeTranscriberClient : ITranscriberClient
    {
        public TranscriberFileResponse? Response { get; init; }

        public Task<TranscriberFileResponse> TranscribeFileAsync(TranscriberFileRequest request, CancellationToken ct = default)
            => Task.FromResult(Response!);
    }

    private sealed class FakeMetadataGenerator : IVideoMetadataGenerator
    {
        public GeneratedVideoMetadata? Result { get; init; }
        public Exception? ExceptionToThrow { get; init; }
        public int CallCount { get; private set; }

        public Task<GeneratedVideoMetadata?> GenerateAsync(VideoMetadataGenerationContext context, CancellationToken ct = default)
        {
            CallCount++;
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            return Task.FromResult(Result);
        }
    }
}
