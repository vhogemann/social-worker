using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Uploads;

public interface IVideoUploadService
{
    Task<UploadOperationResult<UploadSessionResponse>> CreateSessionAsync(
        Guid userId,
        CreateUploadSessionRequest request,
        CancellationToken ct = default);

    Task<UploadOperationResult<UploadSessionResponse>> GetSessionAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken ct = default);

    Task<UploadOperationResult<UploadChunkResult>> UploadChunkAsync(
        Guid userId,
        Guid sessionId,
        int chunkIndex,
        Stream chunkStream,
        CancellationToken ct = default);

    Task<UploadOperationResult<CompleteUploadResult>> CompleteSessionAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken ct = default);

    Task<int> CleanupExpiredSessionsAsync(CancellationToken ct = default);
}

public sealed class VideoUploadService : IVideoUploadService
{
    private const int CopyBufferSize = 128 * 1024;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".webm", ".mkv", ".m4v", ".avi"
    };

    private readonly VideoStudioDbContext _db;
    private readonly IBackgroundTaskQueue _taskQueue;
    private readonly VideoStudioOptions _options;
    private readonly ILogger<VideoUploadService> _logger;

    public VideoUploadService(
        VideoStudioDbContext db,
        IBackgroundTaskQueue taskQueue,
        IOptions<VideoStudioOptions> options,
        ILogger<VideoUploadService> logger)
    {
        _db = db;
        _taskQueue = taskQueue;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<UploadOperationResult<UploadSessionResponse>> CreateSessionAsync(
        Guid userId,
        CreateUploadSessionRequest request,
        CancellationToken ct = default)
    {
        if (request.TotalSizeBytes <= 0 || request.TotalSizeBytes > _options.MaxUploadBytes)
        {
            return UploadOperationResult<UploadSessionResponse>.Fail(
                $"File size must be between 1 byte and {_options.MaxUploadBytes} bytes.");
        }

        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            return UploadOperationResult<UploadSessionResponse>.Fail("FileName is required.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .FirstOrDefaultAsync(p => p.Id == request.ProjectId && p.UserId == userId, ct);

        if (project is null)
        {
            return UploadOperationResult<UploadSessionResponse>.NotFound("Video project not found.");
        }

        var nextIndex = project.SourceClips.Count == 0
            ? (string.IsNullOrWhiteSpace(project.RawVideoPath) ? 1 : 2)
            : project.SourceClips.Max(c => c.ClipIndex) + 1;

        var defaultClipTitle = Path.GetFileNameWithoutExtension(Path.GetFileName(request.FileName.Trim()));
        var clipTitle = string.IsNullOrWhiteSpace(request.ClipTitle) ? defaultClipTitle : request.ClipTitle;
        var clip = VideoSourceClip.Create(project.Id, nextIndex, clipTitle);
        _db.VideoSourceClips.Add(clip);

        var chunkSize = Math.Max(1024 * 1024, _options.ChunkSizeBytes);
        var session = VideoUploadSession.Create(
            project.Id,
            userId,
            request.FileName,
            request.ContentType,
            request.TotalSizeBytes,
            chunkSize,
            _options.UploadSessionTtlHours,
            clip.Id);

        var tempDir = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, session.TempDirectory);
        Directory.CreateDirectory(tempDir);

        _db.VideoUploadSessions.Add(session);
        await _db.SaveChangesAsync(ct);

        return UploadOperationResult<UploadSessionResponse>.Ok(new UploadSessionResponse(session));
    }

    public async Task<UploadOperationResult<UploadSessionResponse>> GetSessionAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken ct = default)
    {
        var session = await _db.VideoUploadSessions
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);

        if (session is null)
        {
            return UploadOperationResult<UploadSessionResponse>.NotFound("Upload session not found.");
        }

        return UploadOperationResult<UploadSessionResponse>.Ok(new UploadSessionResponse(session));
    }

    public async Task<UploadOperationResult<UploadChunkResult>> UploadChunkAsync(
        Guid userId,
        Guid sessionId,
        int chunkIndex,
        Stream chunkStream,
        CancellationToken ct = default)
    {
        var session = await _db.VideoUploadSessions
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);

        if (session is null)
        {
            return UploadOperationResult<UploadChunkResult>.NotFound("Upload session not found.");
        }

        if (session.Status != VideoUploadStatus.Active)
        {
            return UploadOperationResult<UploadChunkResult>.Fail($"Upload session is in state '{session.Status}'.");
        }

        if (session.ExpiresAt <= DateTime.UtcNow)
        {
            session.MarkExpired();
            await _db.SaveChangesAsync(ct);
            return UploadOperationResult<UploadChunkResult>.Fail("Upload session has expired.");
        }

        if (chunkIndex < 0 || chunkIndex >= session.TotalChunks)
        {
            return UploadOperationResult<UploadChunkResult>.Fail(
                $"Chunk index {chunkIndex} is out of range [0, {session.TotalChunks - 1}].");
        }

        var tempDir = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, session.TempDirectory);
        Directory.CreateDirectory(tempDir);

        var partPath = Path.Combine(tempDir, FormatPartFileName(chunkIndex));
        var stagingPath = partPath + $".{Guid.NewGuid():N}.tmp";
        long bytesWritten = 0;
        var maxAllowedChunkBytes = (long)session.ChunkSizeBytes + 4096;

        try
        {
            await using (var fs = new FileStream(
                stagingPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                CopyBufferSize,
                useAsync: true))
            {
                var buffer = new byte[CopyBufferSize];
                int read;
                while ((read = await chunkStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    bytesWritten += read;
                    if (bytesWritten > maxAllowedChunkBytes)
                    {
                        throw new InvalidOperationException("Chunk exceeds configured chunk size.");
                    }

                    await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                }
            }

            if (bytesWritten == 0)
            {
                File.Delete(stagingPath);
                return UploadOperationResult<UploadChunkResult>.Fail("Chunk payload cannot be empty.");
            }

            File.Move(stagingPath, partPath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TryDeleteFile(stagingPath);
            _logger.LogError(ex, "Failed writing upload chunk {ChunkIndex} for session {SessionId}.", chunkIndex, sessionId);
            return UploadOperationResult<UploadChunkResult>.Fail(ex.Message);
        }

        session.RecordChunk(chunkIndex);
        await _db.SaveChangesAsync(ct);

        return UploadOperationResult<UploadChunkResult>.Ok(
            new UploadChunkResult(new UploadSessionResponse(session), chunkIndex, bytesWritten));
    }

    public async Task<UploadOperationResult<CompleteUploadResult>> CompleteSessionAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken ct = default)
    {
        var session = await _db.VideoUploadSessions
            .Include(s => s.Project)
            .Include(s => s.Clip)
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, ct);

        if (session is null || session.Project is null)
        {
            return UploadOperationResult<CompleteUploadResult>.NotFound("Upload session not found.");
        }

        if (session.Status == VideoUploadStatus.Completed)
        {
            var completedPath = session.Clip?.RawVideoPath ?? session.Project.RawVideoPath;
            if (!string.IsNullOrWhiteSpace(completedPath))
            {
                var existingTaskId = await EnqueueIngestAsync(session.Project.Id, session.ClipId, ct);
                return UploadOperationResult<CompleteUploadResult>.Ok(
                    new CompleteUploadResult(new UploadSessionResponse(session), completedPath, existingTaskId, session.ClipId));
            }
        }

        if (session.Status != VideoUploadStatus.Active)
        {
            return UploadOperationResult<CompleteUploadResult>.Fail($"Upload session cannot be completed in state '{session.Status}'.");
        }

        if (!session.HasAllChunks())
        {
            var missingCount = session.TotalChunks - session.GetReceivedChunks().Count;
            return UploadOperationResult<CompleteUploadResult>.Fail($"Missing {missingCount} upload chunk(s).");
        }

        var tempDir = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, session.TempDirectory);
        for (var i = 0; i < session.TotalChunks; i++)
        {
            var partPath = Path.Combine(tempDir, FormatPartFileName(i));
            if (!File.Exists(partPath))
            {
                return UploadOperationResult<CompleteUploadResult>.Fail($"Chunk file {i} is missing on disk.");
            }
        }

        session.MarkAssembling();
        await _db.SaveChangesAsync(ct);

        var extension = Path.GetExtension(session.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            extension = ".mp4";
        }

        var relativeRawPath = session.Clip is not null
            ? $"projects/{session.ProjectId:D}/clips/{session.Clip.Id:D}/raw{extension.ToLowerInvariant()}"
            : $"projects/{session.ProjectId:D}/raw{extension.ToLowerInvariant()}";
        var fullRawPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, relativeRawPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullRawPath)!);
        var stagingRawPath = fullRawPath + $".{Guid.NewGuid():N}.assembling";

        try
        {
            await using (var output = new FileStream(
                stagingRawPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                CopyBufferSize,
                useAsync: true))
            {
                for (var i = 0; i < session.TotalChunks; i++)
                {
                    var partPath = Path.Combine(tempDir, FormatPartFileName(i));
                    await using var part = new FileStream(
                        partPath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        CopyBufferSize,
                        useAsync: true);
                    await part.CopyToAsync(output, CopyBufferSize, ct);
                }
            }

            File.Move(stagingRawPath, fullRawPath, overwrite: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TryDeleteFile(stagingRawPath);
            session.MarkFailed($"Failed assembling upload: {ex.Message}");
            await _db.SaveChangesAsync(ct);
            _logger.LogError(ex, "Failed assembling upload session {SessionId}.", sessionId);
            return UploadOperationResult<CompleteUploadResult>.Fail($"Failed assembling video: {ex.Message}");
        }

        session.MarkCompleted();
        session.Clip?.MarkRawUploaded(relativeRawPath);
        if (session.Clip is null || session.Clip.ClipIndex == 1 || session.Project.CurrentEdlRevision == 0)
        {
            session.Project.MarkRawUploaded(relativeRawPath);
        }
        await _db.SaveChangesAsync(ct);

        TryDeleteDirectory(tempDir);

        var ingestTaskId = await EnqueueIngestAsync(session.ProjectId, session.ClipId, ct);

        return UploadOperationResult<CompleteUploadResult>.Ok(
            new CompleteUploadResult(new UploadSessionResponse(session), relativeRawPath, ingestTaskId, session.ClipId));
    }

    public async Task<int> CleanupExpiredSessionsAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var expiredSessions = await _db.VideoUploadSessions
            .Where(s => s.ExpiresAt <= now && (s.Status == VideoUploadStatus.Active || s.Status == VideoUploadStatus.Assembling))
            .ToListAsync(ct);

        foreach (var session in expiredSessions)
        {
            session.MarkExpired();
            if (!string.IsNullOrWhiteSpace(session.TempDirectory))
            {
                var tempDir = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, session.TempDirectory);
                TryDeleteDirectory(tempDir);
            }
        }

        if (expiredSessions.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
        }

        return expiredSessions.Count;
    }

    private Task<Guid> EnqueueIngestAsync(Guid projectId, Guid? clipId, CancellationToken ct)
    {
        var dedupKey = clipId.HasValue
            ? $"video-ingest:{projectId:D}:{clipId.Value:D}"
            : $"video-ingest:{projectId:D}";

        return _taskQueue.EnqueueAsync(
            VideoIngestTaskHandler.TaskTypeName,
            new VideoIngestTaskPayload(projectId, clipId),
            new EnqueueTaskOptions
            {
                DeduplicationKey = dedupKey,
                MaxAttempts = 3
            },
            ct);
    }

    private static string FormatPartFileName(int chunkIndex) => $"chunk_{chunkIndex:D6}.part";

    private void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed cleaning up temporary file {Path}.", path);
        }
    }

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed cleaning up upload directory {Path}.", path);
        }
    }
}
