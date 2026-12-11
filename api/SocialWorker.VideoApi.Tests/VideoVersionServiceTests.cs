using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;
using Xunit;

namespace SocialWorker.VideoApi.Tests;

public sealed class VideoVersionServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static (
        VideoProjectService ProjectService,
        VideoVersionService VersionService,
        VideoVisualAssetService AssetService,
        FakeBackgroundTaskQueue Queue) CreateServices(VideoStudioDbContext db, TempVideoWorkspace workspace)
    {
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
        var edlDeriver = new VideoVersionEdlDeriver();
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);

        var versionService = new VideoVersionService(
            db,
            edlValidator,
            edlBuilder,
            edlDeriver,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoVersionService>.Instance);

        var projectService = new VideoProjectService(
            db,
            edlValidator,
            edlBuilder,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance,
            captionBuilder: null,
            versionService: versionService);

        var assetService = new VideoVisualAssetService(
            db,
            null!,
            null!,
            null!,
            signedUrls,
            null!,
            null!,
            null!,
            options,
            NullLogger<VideoVisualAssetService>.Instance);

        return (projectService, versionService, assetService, queue);
    }

    private static async Task<(Guid UserId, Guid ProjectId, Guid Clip1Id, Guid Clip2Id)> SeedProjectWithTwoClipsAsync(
        VideoStudioDbContext db,
        VideoProjectService projectService,
        VideoVersionService versionService)
    {
        var userId = Guid.NewGuid();
        var created = await projectService.CreateAsync(
            userId,
            new CreateVideoProjectRequest("Launch Keynote", "Highlight reel", VideoAspectRatio.Landscape16x9, VideoFramingMode.Crop, 300, "en", ["keynote"]));

        Assert.True(created.IsSuccess);
        var projectId = created.Value!.Id;

        var project = await db.VideoProjects.FindAsync(projectId);
        Assert.NotNull(project);

        var clip1 = VideoSourceClip.Create(projectId, 1, "Clip 1");
        clip1.MarkRawUploaded($"projects/{projectId:D}/clips/{clip1.Id:D}/raw.mp4");
        clip1.ApplyAnalysisResults(20.0, 1920, 1080, 30.0, $"projects/{projectId:D}/audio1.wav", $"projects/{projectId:D}/proxy1.mp4", "[]", "[]");
        clip1.MarkReady($"projects/{projectId:D}/transcript1.json");

        var clip2 = VideoSourceClip.Create(projectId, 2, "Clip 2");
        clip2.MarkRawUploaded($"projects/{projectId:D}/clips/{clip2.Id:D}/raw.mp4");
        clip2.ApplyAnalysisResults(15.0, 1920, 1080, 30.0, $"projects/{projectId:D}/audio2.wav", $"projects/{projectId:D}/proxy2.mp4", "[]", "[]");
        clip2.MarkReady($"projects/{projectId:D}/transcript2.json");

        db.VideoSourceClips.AddRange(clip1, clip2);
        project!.MarkRawUploaded(clip1.RawVideoPath!);
        project.ApplyAnalysisResults(35.0, 1920, 1080, 30.0, clip1.AudioPath!, clip1.ProxyVideoPath!, "[]", "[]");

        var baselineEdl = new VideoEdl
        {
            AspectRatio = "16:9",
            FramingMode = "crop",
            TargetDurationSeconds = 300,
            Segments =
            [
                new VideoEdlSegment { Id = "seg_1", ClipId = clip1.Id, SourceStart = 0, SourceEnd = 20, Label = "Opening" },
                new VideoEdlSegment { Id = "seg_2", ClipId = clip2.Id, SourceStart = 0, SourceEnd = 15, Label = "Demo" }
            ]
        };

        var edlJson = JsonSerializer.Serialize(baselineEdl, JsonOptions);
        project.ApplyTranscriptAndInitialEdl(clip1.TranscriptPath!, "en", edlJson, 1);

        var primary = await versionService.EnsurePrimaryVersionAsync(project);
        primary.ApplyEdlRevision(edlJson, 1);

        var rev = VideoEdlRevision.Create(projectId, 1, VideoEdlRevisionAuthor.Baseline, "Initial EDL", edlJson, 35.0, primary.Id);
        db.VideoEdlRevisions.Add(rev);
        await db.SaveChangesAsync();

        return (userId, projectId, clip1.Id, clip2.Id);
    }

    [Fact]
    public async Task ProjectCreate_AutoCreatesPrimaryVersionAndTracksLineage()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var (projectService, versionService, _, _) = CreateServices(testDb.Db, workspace);

        var (userId, projectId, _, _) = await SeedProjectWithTwoClipsAsync(testDb.Db, projectService, versionService);

        var versionsRes = await versionService.ListAsync(userId, projectId);
        Assert.True(versionsRes.IsSuccess);
        var primary = Assert.Single(versionsRes.Value!);
        Assert.True(primary.IsPrimary);
        Assert.Equal("Main Edit", primary.Title);
        Assert.Equal(projectId, primary.Id);

        var createShort = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Short Hook",
            Kind: VideoVersionKind.Short,
            AspectRatio: VideoAspectRatio.Portrait9x16,
            FramingMode: VideoFramingMode.Crop,
            TargetDurationSeconds: 20,
            SegmentIds: ["seg_1"]));

        Assert.True(createShort.IsSuccess);
        var derived = createShort.Value!;
        Assert.False(derived.IsPrimary);
        Assert.Equal(primary.Id, derived.SourceVersionId);
        Assert.Equal(1, derived.SourceEdlRevision);
        Assert.False(derived.ParentUpdatedSinceFork);
        Assert.False(derived.NeedsReRender);
        Assert.Null(derived.RenderedEdlRevision);

        var updatedPrimaryEdl = new VideoEdl
        {
            AspectRatio = "16:9",
            FramingMode = "crop",
            TargetDurationSeconds = 300,
            Segments =
            [
                new VideoEdlSegment { Id = "seg_1", SourceStart = 1, SourceEnd = 19, Label = "Trimmed Opening" }
            ]
        };

        var primaryEdlRes = await versionService.UpdateEdlAsync(userId, projectId, primary.Id, new UpdateEdlRequest(updatedPrimaryEdl, "Trim intro"));
        Assert.True(primaryEdlRes.IsSuccess);

        var refreshedDerived = await versionService.GetAsync(userId, projectId, derived.Id);
        Assert.True(refreshedDerived.IsSuccess);
        Assert.True(refreshedDerived.Value!.ParentUpdatedSinceFork);
    }

    [Fact]
    public async Task DeleteVersion_RejectsPrimaryAndInFlightRender()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var (projectService, versionService, _, _) = CreateServices(testDb.Db, workspace);
        var (userId, projectId, _, _) = await SeedProjectWithTwoClipsAsync(testDb.Db, projectService, versionService);

        var deletePrimary = await versionService.DeleteAsync(userId, projectId, projectId);
        Assert.False(deletePrimary.IsSuccess);

        var createShort = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Busy Short",
            Kind: VideoVersionKind.Short,
            SegmentIds: ["seg_1"]));
        Assert.True(createShort.IsSuccess);
        var shortId = createShort.Value!.Id;

        var entity = await testDb.Db.VideoProjectVersions.FindAsync(shortId);
        entity!.MarkRendering("job-1", "libx264");
        await testDb.Db.SaveChangesAsync();

        var deleteRendering = await versionService.DeleteAsync(userId, projectId, shortId);
        Assert.False(deleteRendering.IsSuccess);

        entity.MarkFailed("Cancelled");
        await testDb.Db.SaveChangesAsync();

        var deleteAfter = await versionService.DeleteAsync(userId, projectId, shortId);
        Assert.True(deleteAfter.IsSuccess);
    }

    [Fact]
    public async Task DeleteClipAndAsset_BlockedWhenReferencedByNonPrimaryVersion()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var (projectService, versionService, assetService, _) = CreateServices(testDb.Db, workspace);
        var (userId, projectId, clip1Id, clip2Id) = await SeedProjectWithTwoClipsAsync(testDb.Db, projectService, versionService);

        var asset = VideoVisualAsset.Create(
            projectId,
            VideoVisualAssetKind.Chart,
            "Growth Chart",
            $"projects/{projectId:D}/assets/chart.png",
            1080,
            1080);
        testDb.Db.VideoVisualAssets.Add(asset);
        await testDb.Db.SaveChangesAsync();

        var createShort = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Clip2 Short",
            Kind: VideoVersionKind.Short,
            SegmentIds: ["seg_2"]));
        Assert.True(createShort.IsSuccess);
        var shortId = createShort.Value!.Id;

        var shortEdlWithAsset = new VideoEdl
        {
            AspectRatio = "9:16",
            FramingMode = "crop",
            TargetDurationSeconds = 15,
            Segments =
            [
                new VideoEdlSegment { Id = "seg_2", ClipId = clip2Id, SourceStart = 0, SourceEnd = 15, Label = "Demo" }
            ],
            Overlays =
            [
                new VideoEdlOverlay
                {
                    Id = "ov_1",
                    MediaAssetId = asset.Id,
                    Kind = "chart",
                    TimelineStart = 1,
                    TimelineEnd = 5,
                    Layout = "split_top"
                }
            ]
        };

        var updateShort = await versionService.UpdateEdlAsync(userId, projectId, shortId, new UpdateEdlRequest(shortEdlWithAsset, "Attach chart"));
        Assert.True(updateShort.IsSuccess);

        var primaryWithoutClip2 = new VideoEdl
        {
            AspectRatio = "16:9",
            FramingMode = "crop",
            TargetDurationSeconds = 300,
            Segments =
            [
                new VideoEdlSegment { Id = "seg_1", ClipId = clip1Id, SourceStart = 0, SourceEnd = 20, Label = "Opening" }
            ]
        };
        var updatePrimary = await versionService.UpdateEdlAsync(userId, projectId, projectId, new UpdateEdlRequest(primaryWithoutClip2, "Remove clip 2 from primary"));
        Assert.True(updatePrimary.IsSuccess);

        var deleteClip2 = await projectService.DeleteClipAsync(userId, projectId, clip2Id);
        Assert.False(deleteClip2.IsSuccess);
        Assert.Contains("one or more project versions", deleteClip2.Error, StringComparison.OrdinalIgnoreCase);

        var deleteAsset = await assetService.DeleteAssetAsync(userId, projectId, asset.Id);
        Assert.False(deleteAsset.IsSuccess);
        Assert.Contains("one or more project versions", deleteAsset.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task IsolatedRevisionsAndBatchRender_QueuesUnrenderedAndStaleOnly()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var (projectService, versionService, _, queue) = CreateServices(testDb.Db, workspace);
        var (userId, projectId, _, _) = await SeedProjectWithTwoClipsAsync(testDb.Db, projectService, versionService);

        var shortARes = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Short A",
            Kind: VideoVersionKind.Short,
            SegmentIds: ["seg_1"]));
        var shortBRes = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Short B",
            Kind: VideoVersionKind.Short,
            SegmentIds: ["seg_2"]));
        Assert.True(shortARes.IsSuccess);
        Assert.True(shortBRes.IsSuccess);

        var shortA = shortARes.Value!;
        var shortB = shortBRes.Value!;
        Assert.Equal(1, shortA.CurrentEdlRevision);
        Assert.Equal(1, shortB.CurrentEdlRevision);

        var shortAEdl = new VideoEdl
        {
            AspectRatio = "9:16",
            FramingMode = "crop",
            TargetDurationSeconds = 20,
            Segments = [new VideoEdlSegment { Id = "seg_1", SourceStart = 2, SourceEnd = 18 }]
        };
        var rev2Res = await versionService.UpdateEdlAsync(userId, projectId, shortA.Id, new UpdateEdlRequest(shortAEdl, "Trim A"));
        Assert.True(rev2Res.IsSuccess);
        Assert.Equal(2, rev2Res.Value!.RevisionNumber);

        var primaryVersion = await testDb.Db.VideoProjectVersions.FindAsync(projectId);
        var shortAEntity = await testDb.Db.VideoProjectVersions.FindAsync(shortA.Id);
        var shortBEntity = await testDb.Db.VideoProjectVersions.FindAsync(shortB.Id);

        primaryVersion!.MarkRendered(
            $"projects/{projectId:D}/versions/{projectId:D}/output.mp4",
            20.0,
            primaryVersion.CurrentEdlRevision,
            "libx264");
        shortAEntity!.MarkRendered(
            $"projects/{projectId:D}/versions/{shortA.Id:D}/output.mp4",
            16.0,
            1,
            "libx264");
        shortBEntity!.MarkRendering("job-2", "libx264");
        await testDb.Db.SaveChangesAsync();

        var shortCRes = await versionService.CreateAsync(userId, projectId, new CreateVideoVersionRequest(
            Title: "Short C",
            Kind: VideoVersionKind.Short,
            SegmentIds: ["seg_1"]));
        Assert.True(shortCRes.IsSuccess);
        var shortCId = shortCRes.Value!.Id;

        var refreshedPrimary = await versionService.GetAsync(userId, projectId, projectId);
        var refreshedA = await versionService.GetAsync(userId, projectId, shortA.Id);
        var refreshedC = await versionService.GetAsync(userId, projectId, shortCId);
        Assert.False(refreshedPrimary.Value!.NeedsReRender);
        Assert.True(refreshedA.Value!.NeedsReRender);
        Assert.False(refreshedC.Value!.NeedsReRender);
        Assert.Null(refreshedC.Value.RenderedEdlRevision);

        var batchRes = await versionService.TriggerBatchRenderAsync(userId, projectId, new BatchRenderRequest(IncludeUpToDate: false));
        Assert.True(batchRes.IsSuccess);

        var queuedIds = batchRes.Value!.Queued.Select(q => q.VersionId).ToHashSet();
        var skippedIds = batchRes.Value.SkippedVersionIds.ToHashSet();

        Assert.Contains(shortA.Id, queuedIds);
        Assert.Contains(shortCId, queuedIds);
        Assert.DoesNotContain(projectId, queuedIds);
        Assert.DoesNotContain(shortB.Id, queuedIds);

        Assert.Contains(projectId, skippedIds);
        Assert.Contains(shortB.Id, skippedIds);
        Assert.Equal(2, queue.Enqueued.Count);
    }
}
