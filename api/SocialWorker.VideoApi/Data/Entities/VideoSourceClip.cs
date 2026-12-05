namespace SocialWorker.VideoApi.Data.Entities;

public class VideoSourceClip
{
    protected VideoSourceClip()
    {
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public int ClipIndex { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public VideoSourceClipStatus Status { get; private set; }
    public string? StatusMessage { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? RawVideoPath { get; private set; }
    public string? AudioPath { get; private set; }
    public string? ProxyVideoPath { get; private set; }
    public string? TranscriptPath { get; private set; }
    public double? DurationSeconds { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public double? Fps { get; private set; }
    public string SilenceIntervalsJson { get; private set; } = "[]";
    public string WaveformPeaksJson { get; private set; } = "[]";
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public VideoProject? Project { get; private set; }

    public static VideoSourceClip Create(Guid projectId, int clipIndex, string? title)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException("ProjectId is required.", nameof(projectId));
        }

        if (clipIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(clipIndex), "ClipIndex must be positive.");
        }

        var normalizedTitle = NormalizeTitle(title, $"Clip {clipIndex}");
        var now = DateTime.UtcNow;

        return new VideoSourceClip
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            ClipIndex = clipIndex,
            Title = normalizedTitle,
            Status = VideoSourceClipStatus.Uploading,
            StatusMessage = "Waiting for clip upload.",
            SilenceIntervalsJson = "[]",
            WaveformPeaksJson = "[]",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Rename(string? title)
    {
        Title = NormalizeTitle(title, $"Clip {ClipIndex}");
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkRawUploaded(string rawVideoPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawVideoPath);
        RawVideoPath = rawVideoPath;
        Status = VideoSourceClipStatus.Ingesting;
        StatusMessage = "Upload complete. Queued for analysis and transcription.";
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkIngesting(string message)
    {
        Status = VideoSourceClipStatus.Ingesting;
        StatusMessage = Truncate(message, 1000);
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ApplyAnalysisResults(
        double durationSeconds,
        int width,
        int height,
        double fps,
        string audioPath,
        string proxyVideoPath,
        string silenceIntervalsJson,
        string waveformPeaksJson)
    {
        DurationSeconds = durationSeconds;
        Width = width;
        Height = height;
        Fps = fps;
        AudioPath = audioPath;
        ProxyVideoPath = proxyVideoPath;
        SilenceIntervalsJson = string.IsNullOrWhiteSpace(silenceIntervalsJson) ? "[]" : silenceIntervalsJson;
        WaveformPeaksJson = string.IsNullOrWhiteSpace(waveformPeaksJson) ? "[]" : waveformPeaksJson;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkReady(string transcriptPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transcriptPath);
        TranscriptPath = transcriptPath;
        Status = VideoSourceClipStatus.Ready;
        StatusMessage = "Clip analyzed and transcribed.";
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkFailed(string errorMessage)
    {
        Status = VideoSourceClipStatus.Failed;
        ErrorMessage = errorMessage;
        StatusMessage = Truncate(errorMessage, 1000);
        UpdatedAt = DateTime.UtcNow;
    }

    private static string NormalizeTitle(string? title, string fallback)
    {
        var normalized = string.IsNullOrWhiteSpace(title) ? fallback : title.Trim();
        return normalized.Length > 200 ? normalized[..200] : normalized;
    }

    private static string Truncate(string message, int maxLen)
        => message.Length > maxLen ? message[..maxLen] : message;
}
