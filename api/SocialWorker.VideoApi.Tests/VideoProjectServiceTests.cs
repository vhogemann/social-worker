using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.MediaPipeline;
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
}
