using System.Text.Json;

namespace SocialWorker.VideoApi.Data.Entities;

public class VideoUploadSession
{
    protected VideoUploadSession()
    {
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? ClipId { get; private set; }
    public Guid UserId { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string? ContentType { get; private set; }
    public long TotalSizeBytes { get; private set; }
    public int ChunkSizeBytes { get; private set; }
    public int TotalChunks { get; private set; }
    public string ReceivedChunksJson { get; private set; } = "[]";
    public VideoUploadStatus Status { get; private set; }
    public string TempDirectory { get; private set; } = string.Empty;
    public string? ErrorMessage { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    public VideoProject? Project { get; private set; }
    public VideoSourceClip? Clip { get; private set; }

    public static VideoUploadSession Create(
        Guid projectId,
        Guid userId,
        string fileName,
        string? contentType,
        long totalSizeBytes,
        int chunkSizeBytes,
        int ttlHours = 48,
        Guid? clipId = null)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException("ProjectId is required.", nameof(projectId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        if (totalSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalSizeBytes), "Total size must be positive.");
        }

        if (chunkSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkSizeBytes), "Chunk size must be positive.");
        }

        var id = Guid.NewGuid();
        var totalChunks = (int)((totalSizeBytes + chunkSizeBytes - 1) / chunkSizeBytes);
        var sanitizedName = Path.GetFileName(fileName.Trim());
        if (sanitizedName.Length > 255)
        {
            sanitizedName = sanitizedName[..255];
        }

        var now = DateTime.UtcNow;
        return new VideoUploadSession
        {
            Id = id,
            ProjectId = projectId,
            ClipId = clipId,
            UserId = userId,
            FileName = string.IsNullOrWhiteSpace(sanitizedName) ? "upload.mp4" : sanitizedName,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? null : contentType.Trim(),
            TotalSizeBytes = totalSizeBytes,
            ChunkSizeBytes = chunkSizeBytes,
            TotalChunks = totalChunks,
            ReceivedChunksJson = "[]",
            Status = VideoUploadStatus.Active,
            TempDirectory = $"uploads/{id}",
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = now.AddHours(Math.Max(1, ttlHours))
        };
    }

    public IReadOnlyList<int> GetReceivedChunks()
    {
        try
        {
            return JsonSerializer.Deserialize<List<int>>(ReceivedChunksJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void RecordChunk(int chunkIndex)
    {
        if (chunkIndex < 0 || chunkIndex >= TotalChunks)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkIndex));
        }

        var existing = GetReceivedChunks().ToHashSet();
        if (existing.Add(chunkIndex))
        {
            var sorted = existing.OrderBy(x => x).ToList();
            ReceivedChunksJson = JsonSerializer.Serialize(sorted);
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public bool HasAllChunks() => GetReceivedChunks().Count == TotalChunks;

    public void MarkAssembling()
    {
        Status = VideoUploadStatus.Assembling;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkCompleted()
    {
        Status = VideoUploadStatus.Completed;
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkExpired()
    {
        Status = VideoUploadStatus.Expired;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkFailed(string errorMessage)
    {
        Status = VideoUploadStatus.Failed;
        ErrorMessage = errorMessage;
        UpdatedAt = DateTime.UtcNow;
    }
}
