using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Features.Uploads;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class VideoUploadServiceTests
{
    [Fact]
    public async Task ChunkedUpload_SupportsOutOfOrderChunksRetryAndAssemblesInOrder()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();

        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            ChunkSizeBytes = 1024 * 1024,
            MaxUploadBytes = 50 * 1024 * 1024
        });

        var service = new VideoUploadService(
            testDb.Db,
            queue,
            options,
            NullLogger<VideoUploadService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Phone Recording");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var chunk0Data = new byte[1024 * 1024];
        Array.Fill(chunk0Data, (byte)'A');
        var chunk1Data = Encoding.UTF8.GetBytes("TRAILING_CHUNK_BYTES_END");
        var totalSize = chunk0Data.Length + chunk1Data.Length;

        var createResult = await service.CreateSessionAsync(
            userId,
            new CreateUploadSessionRequest(project.Id, "camera_roll.mov", "video/quicktime", totalSize));

        Assert.True(createResult.IsSuccess);
        Assert.Equal(2, createResult.Value!.TotalChunks);

        var sessionId = createResult.Value.Id;

        await using (var ms1 = new MemoryStream(chunk1Data))
        {
            var r1 = await service.UploadChunkAsync(userId, sessionId, 1, ms1);
            Assert.True(r1.IsSuccess);
            Assert.Equal([1], r1.Value!.Session.ReceivedChunks);
        }

        var prematureComplete = await service.CompleteSessionAsync(userId, sessionId);
        Assert.False(prematureComplete.IsSuccess);

        await using (var ms0 = new MemoryStream(chunk0Data))
        {
            var r0 = await service.UploadChunkAsync(userId, sessionId, 0, ms0);
            Assert.True(r0.IsSuccess);
            Assert.Equal([0, 1], r0.Value!.Session.ReceivedChunks);
        }

        var completeResult = await service.CompleteSessionAsync(userId, sessionId);
        Assert.True(completeResult.IsSuccess);
        Assert.NotNull(completeResult.Value!.ClipId);
        var expectedRelPath = $"projects/{project.Id:D}/clips/{completeResult.Value.ClipId:D}/raw.mov";
        Assert.Equal(expectedRelPath, completeResult.Value.RawVideoPath);

        var fullRawPath = Path.Combine(
            workspace.VideosRoot,
            "projects",
            project.Id.ToString("D"),
            "clips",
            completeResult.Value.ClipId.Value.ToString("D"),
            "raw.mov");
        Assert.True(File.Exists(fullRawPath));
        var assembled = await File.ReadAllBytesAsync(fullRawPath);
        Assert.Equal(totalSize, assembled.Length);
        Assert.Equal((byte)'A', assembled[0]);
        Assert.Equal(chunk1Data, assembled.Skip(chunk0Data.Length).ToArray());

        var tempSessionDir = Path.Combine(workspace.VideosRoot, "uploads", sessionId.ToString("D"));
        Assert.False(Directory.Exists(tempSessionDir));

        var updatedProject = await testDb.Db.VideoProjects.FindAsync(project.Id);
        Assert.Equal(VideoProjectStatus.Ingesting, updatedProject!.Status);
        Assert.Single(queue.Enqueued);
        Assert.Equal(VideoIngestTaskHandler.TaskTypeName, queue.Enqueued[0].TaskType);
    }

    [Fact]
    public async Task MultiClipUploads_CreateSequentialClipsAndKeepExistingReadyProjectUsable()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();

        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            ChunkSizeBytes = 1024 * 1024,
            MaxUploadBytes = 50 * 1024 * 1024
        });

        var service = new VideoUploadService(
            testDb.Db,
            queue,
            options,
            NullLogger<VideoUploadService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Multi-Clip Project");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var clip1Bytes = Encoding.UTF8.GetBytes("CLIP_ONE_DATA");
        var create1 = await service.CreateSessionAsync(
            userId,
            new CreateUploadSessionRequest(project.Id, "intro.mp4", "video/mp4", clip1Bytes.Length));
        Assert.True(create1.IsSuccess);

        await using (var s1 = new MemoryStream(clip1Bytes))
        {
            Assert.True((await service.UploadChunkAsync(userId, create1.Value!.Id, 0, s1)).IsSuccess);
        }

        var complete1 = await service.CompleteSessionAsync(userId, create1.Value!.Id);
        Assert.True(complete1.IsSuccess);
        Assert.NotNull(complete1.Value!.ClipId);

        var loadedProject = await testDb.Db.VideoProjects.FindAsync(project.Id);
        loadedProject!.ApplyAnalysisResults(10.0, 1920, 1080, 30.0, "a.wav", "p.mp4", "[]", "[]");
        loadedProject.ApplyTranscriptAndInitialEdl("t.json", "en", "{}", 1);
        await testDb.Db.SaveChangesAsync();
        Assert.Equal(VideoProjectStatus.ReadyForReview, loadedProject.Status);

        var clip2Bytes = Encoding.UTF8.GetBytes("CLIP_TWO_DATA");
        var create2 = await service.CreateSessionAsync(
            userId,
            new CreateUploadSessionRequest(project.Id, "extra.mov", "video/quicktime", clip2Bytes.Length, "Follow-up thoughts"));
        Assert.True(create2.IsSuccess);

        await using (var s2 = new MemoryStream(clip2Bytes))
        {
            Assert.True((await service.UploadChunkAsync(userId, create2.Value!.Id, 0, s2)).IsSuccess);
        }

        var complete2 = await service.CompleteSessionAsync(userId, create2.Value!.Id);
        Assert.True(complete2.IsSuccess);
        Assert.NotNull(complete2.Value!.ClipId);
        Assert.NotEqual(complete1.Value.ClipId, complete2.Value.ClipId);
        Assert.NotEqual(complete1.Value.RawVideoPath, complete2.Value.RawVideoPath);

        var clips = testDb.Db.VideoSourceClips
            .Where(c => c.ProjectId == project.Id)
            .OrderBy(c => c.ClipIndex)
            .ToList();
        Assert.Equal(2, clips.Count);
        Assert.Equal(1, clips[0].ClipIndex);
        Assert.Equal(2, clips[1].ClipIndex);
        Assert.Equal("Follow-up thoughts", clips[1].Title);

        var projectAfterClip2 = await testDb.Db.VideoProjects.FindAsync(project.Id);
        Assert.Equal(VideoProjectStatus.ReadyForReview, projectAfterClip2!.Status);

        Assert.Equal(2, queue.Enqueued.Count);
        var payload1 = Assert.IsType<VideoIngestTaskPayload>(queue.Enqueued[0].Payload);
        var payload2 = Assert.IsType<VideoIngestTaskPayload>(queue.Enqueued[1].Payload);
        Assert.Equal(complete1.Value.ClipId, payload1.ClipId);
        Assert.Equal(complete2.Value.ClipId, payload2.ClipId);
    }

    [Fact]
    public async Task CleanupExpiredSessions_MarksExpiredAndDeletesTempDir()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();

        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var service = new VideoUploadService(
            testDb.Db,
            queue,
            options,
            NullLogger<VideoUploadService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Stale Upload");
        var session = VideoUploadSession.Create(project.Id, userId, "clip.mp4", "video/mp4", 1024, 512, ttlHours: 1);
        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoUploadSessions.Add(session);
        await testDb.Db.SaveChangesAsync();

        var tempDir = Path.Combine(workspace.VideosRoot, session.TempDirectory);
        Directory.CreateDirectory(tempDir);
        await File.WriteAllTextAsync(Path.Combine(tempDir, "chunk_000000.part"), "partial");

        testDb.Db.Entry(session).Property(nameof(VideoUploadSession.ExpiresAt)).CurrentValue = DateTime.UtcNow.AddMinutes(-5);
        await testDb.Db.SaveChangesAsync();

        var cleaned = await service.CleanupExpiredSessionsAsync();

        Assert.Equal(1, cleaned);
        Assert.False(Directory.Exists(tempDir));
        var reloaded = await testDb.Db.VideoUploadSessions.FindAsync(session.Id);
        Assert.Equal(VideoUploadStatus.Expired, reloaded!.Status);
    }
}
