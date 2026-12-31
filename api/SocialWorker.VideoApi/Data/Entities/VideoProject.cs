using System.Text.Json;
using SocialWorker.VideoApi.Features.Agent;

namespace SocialWorker.VideoApi.Data.Entities;

public class VideoProject
{
    public const string DefaultUntitledTitle = "Untitled Video";
    public const int MaxDescriptionLength = 5000;

    protected VideoProject()
    {
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string? GoalPrompt { get; private set; }
    public VideoAspectRatio AspectRatio { get; private set; }
    public VideoFramingMode FramingMode { get; private set; }
    public int TargetDurationSeconds { get; private set; }
    public string? Language { get; private set; }
    public VideoProjectStatus Status { get; private set; }
    public string? StatusMessage { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? RawVideoPath { get; private set; }
    public string? AudioPath { get; private set; }
    public string? ProxyVideoPath { get; private set; }
    public string? TranscriptPath { get; private set; }
    public double? SourceDurationSeconds { get; private set; }
    public int? SourceWidth { get; private set; }
    public int? SourceHeight { get; private set; }
    public double? SourceFps { get; private set; }
    public double? OutputDurationSeconds { get; private set; }
    public string? OutputVideoPath { get; private set; }
    public string? CurrentRenderJobId { get; private set; }
    public int RenderProgressPercent { get; private set; }
    public string? RenderEncoder { get; private set; }
    public string SilenceIntervalsJson { get; private set; } = "[]";
    public string WaveformPeaksJson { get; private set; } = "[]";
    public string? CurrentEdlJson { get; private set; }
    public int CurrentEdlRevision { get; private set; }
    public string TagsJson { get; private set; } = "[]";
    public string SpeakerNamesJson { get; private set; } = "{}";
    public string AgentMessagesJson { get; private set; } = "[]";
    public string PendingQuestionsJson { get; private set; } = "[]";
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public ICollection<VideoSourceClip> SourceClips { get; private set; } = new List<VideoSourceClip>();
    public ICollection<VideoUploadSession> UploadSessions { get; private set; } = new List<VideoUploadSession>();
    public ICollection<VideoProjectVersion> Versions { get; private set; } = new List<VideoProjectVersion>();
    public ICollection<VideoEdlRevision> EdlRevisions { get; private set; } = new List<VideoEdlRevision>();
    public ICollection<VideoVisualAsset> VisualAssets { get; private set; } = new List<VideoVisualAsset>();

    public static VideoProject Create(
        Guid userId,
        string title,
        string? goalPrompt = null,
        VideoAspectRatio aspectRatio = VideoAspectRatio.Auto,
        VideoFramingMode framingMode = VideoFramingMode.Crop,
        int targetDurationSeconds = 600,
        string? language = null,
        IEnumerable<string>? tags = null,
        string? description = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        var normalizedTitle = string.IsNullOrWhiteSpace(title) ? DefaultUntitledTitle : title.Trim();
        if (normalizedTitle.Length > 200)
        {
            normalizedTitle = normalizedTitle[..200];
        }

        if (targetDurationSeconds < 5 || targetDurationSeconds > 14400)
        {
            throw new ArgumentOutOfRangeException(nameof(targetDurationSeconds), "Target duration must be between 5 and 14400 seconds.");
        }

        var now = DateTime.UtcNow;
        var project = new VideoProject
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Title = normalizedTitle,
            Description = NormalizeDescription(description),
            GoalPrompt = string.IsNullOrWhiteSpace(goalPrompt) ? null : goalPrompt.Trim(),
            AspectRatio = aspectRatio,
            FramingMode = framingMode,
            TargetDurationSeconds = targetDurationSeconds,
            Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim(),
            Status = VideoProjectStatus.Uploading,
            StatusMessage = "Waiting for source video upload.",
            SilenceIntervalsJson = "[]",
            WaveformPeaksJson = "[]",
            TagsJson = SerializeTags(tags),
            SpeakerNamesJson = "{}",
            AgentMessagesJson = "[]",
            PendingQuestionsJson = "[]",
            CreatedAt = now,
            UpdatedAt = now
        };

        return project;
    }

    public void UpdateMetadata(
        string? title,
        string? goalPrompt,
        VideoAspectRatio? aspectRatio,
        VideoFramingMode? framingMode,
        int? targetDurationSeconds,
        string? language,
        IEnumerable<string>? tags,
        string? description = null)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            var trimmed = title.Trim();
            Title = trimmed.Length > 200 ? trimmed[..200] : trimmed;
        }

        if (description is not null)
        {
            Description = NormalizeDescription(description);
        }

        if (goalPrompt is not null)
        {
            GoalPrompt = string.IsNullOrWhiteSpace(goalPrompt) ? null : goalPrompt.Trim();
        }

        if (aspectRatio.HasValue)
        {
            AspectRatio = aspectRatio.Value == VideoAspectRatio.Auto
                ? ResolveAspectRatioFromDimensions(SourceWidth, SourceHeight)
                : aspectRatio.Value;
        }

        if (framingMode.HasValue)
        {
            FramingMode = framingMode.Value;
        }

        if (targetDurationSeconds.HasValue)
        {
            if (targetDurationSeconds.Value < 5 || targetDurationSeconds.Value > 14400)
            {
                throw new ArgumentOutOfRangeException(nameof(targetDurationSeconds), "Target duration must be between 5 and 14400 seconds.");
            }

            TargetDurationSeconds = targetDurationSeconds.Value;
        }

        if (language is not null)
        {
            Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
        }

        if (tags is not null)
        {
            TagsJson = SerializeTags(tags);
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public bool HasPlaceholderTitle()
        => string.IsNullOrWhiteSpace(Title)
           || string.Equals(Title.Trim(), DefaultUntitledTitle, StringComparison.OrdinalIgnoreCase);

    public void ApplyGeneratedMetadata(string? title, string? description, bool overwriteTitle = false)
    {
        if (!string.IsNullOrWhiteSpace(title) && (overwriteTitle || HasPlaceholderTitle()))
        {
            var trimmed = title.Trim();
            Title = trimmed.Length > 200 ? trimmed[..200] : trimmed;
        }

        if (!string.IsNullOrWhiteSpace(description))
        {
            Description = NormalizeDescription(description);
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkRawUploaded(string rawVideoPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawVideoPath);
        RawVideoPath = rawVideoPath;
        Status = VideoProjectStatus.Ingesting;
        StatusMessage = "Upload complete. Queued for analysis and transcription.";
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkIngesting(string message)
    {
        Status = VideoProjectStatus.Ingesting;
        StatusMessage = TruncateStatus(message);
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
        SourceDurationSeconds = durationSeconds;
        SourceWidth = width;
        SourceHeight = height;
        SourceFps = fps;
        AudioPath = audioPath;
        ProxyVideoPath = proxyVideoPath;
        SilenceIntervalsJson = string.IsNullOrWhiteSpace(silenceIntervalsJson) ? "[]" : silenceIntervalsJson;
        WaveformPeaksJson = string.IsNullOrWhiteSpace(waveformPeaksJson) ? "[]" : waveformPeaksJson;
        if (AspectRatio == VideoAspectRatio.Auto)
        {
            AspectRatio = ResolveAspectRatioFromDimensions(width, height);
        }
        UpdatedAt = DateTime.UtcNow;
    }

    private static VideoAspectRatio ResolveAspectRatioFromDimensions(int? width, int? height)
    {
        if (width is > 0 && height is > 0)
        {
            return height.Value > width.Value
                ? VideoAspectRatio.Portrait9x16
                : VideoAspectRatio.Landscape16x9;
        }

        return VideoAspectRatio.Auto;
    }

    public void ApplyTranscriptAndInitialEdl(
        string transcriptPath,
        string? detectedLanguage,
        string edlJson,
        int revisionNumber)
    {
        TranscriptPath = transcriptPath;
        if (string.IsNullOrWhiteSpace(Language) && !string.IsNullOrWhiteSpace(detectedLanguage))
        {
            Language = detectedLanguage.Trim();
        }

        CurrentEdlJson = edlJson;
        CurrentEdlRevision = revisionNumber;
        Status = VideoProjectStatus.ReadyForReview;
        StatusMessage = "Transcript and baseline rough cut ready for review.";
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void ApplyEdlRevision(string edlJson, int revisionNumber)
    {
        CurrentEdlJson = edlJson;
        CurrentEdlRevision = revisionNumber;
        if (Status == VideoProjectStatus.Transcribed || Status == VideoProjectStatus.Rendered)
        {
            Status = VideoProjectStatus.ReadyForReview;
        }
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkRendering(string renderJobId, string encoder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(renderJobId);
        CurrentRenderJobId = renderJobId;
        RenderEncoder = encoder;
        RenderProgressPercent = 0;
        Status = VideoProjectStatus.Rendering;
        StatusMessage = "Rendering final video.";
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateRenderProgress(int progressPercent, string? statusMessage = null)
    {
        RenderProgressPercent = Math.Clamp(progressPercent, 0, 100);
        if (!string.IsNullOrWhiteSpace(statusMessage))
        {
            StatusMessage = TruncateStatus(statusMessage);
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkRendered(string outputVideoPath, double outputDurationSeconds, string? encoder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputVideoPath);
        OutputVideoPath = outputVideoPath;
        OutputDurationSeconds = outputDurationSeconds;
        if (!string.IsNullOrWhiteSpace(encoder))
        {
            RenderEncoder = encoder;
        }

        RenderProgressPercent = 100;
        Status = VideoProjectStatus.Rendered;
        StatusMessage = "Final video rendered and ready.";
        ErrorMessage = null;
        var now = DateTime.UtcNow;
        CompletedAt = now;
        UpdatedAt = now;
    }

    public void MarkFailed(string errorMessage)
    {
        Status = VideoProjectStatus.Failed;
        ErrorMessage = errorMessage;
        StatusMessage = TruncateStatus(errorMessage);
        UpdatedAt = DateTime.UtcNow;
    }

    public void SyncFromPrimaryVersion(VideoProjectVersion primary)
    {
        ArgumentNullException.ThrowIfNull(primary);
        if (!primary.IsPrimary)
        {
            return;
        }

        GoalPrompt = primary.GoalPrompt;
        Description = primary.Description;
        AspectRatio = primary.AspectRatio;
        FramingMode = primary.FramingMode;
        TargetDurationSeconds = primary.TargetDurationSeconds;
        CurrentEdlJson = primary.CurrentEdlJson;
        CurrentEdlRevision = primary.CurrentEdlRevision;
        OutputVideoPath = primary.OutputVideoPath;
        OutputDurationSeconds = primary.OutputDurationSeconds;
        CurrentRenderJobId = primary.CurrentRenderJobId;
        RenderProgressPercent = primary.RenderProgressPercent;
        RenderEncoder = primary.RenderEncoder;
        TagsJson = primary.TagsJson;
        AgentMessagesJson = primary.AgentMessagesJson;
        PendingQuestionsJson = primary.PendingQuestionsJson;
        CompletedAt = primary.CompletedAt;

        if (Status != VideoProjectStatus.Uploading && Status != VideoProjectStatus.Ingesting)
        {
            Status = primary.Status switch
            {
                VideoVersionStatus.Editing => VideoProjectStatus.Editing,
                VideoVersionStatus.Rendering => VideoProjectStatus.Rendering,
                VideoVersionStatus.Rendered => VideoProjectStatus.Rendered,
                VideoVersionStatus.Failed => VideoProjectStatus.Failed,
                _ => VideoProjectStatus.ReadyForReview
            };
            StatusMessage = primary.StatusMessage;
            ErrorMessage = primary.ErrorMessage;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public IReadOnlyList<string> GetTags()
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(TagsJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public Dictionary<string, string> GetSpeakerNames()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(SpeakerNamesJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void UpdateSpeakerNames(IDictionary<string, string>? speakerNames)
    {
        var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (speakerNames is not null)
        {
            foreach (var (rawKey, rawValue) in speakerNames)
            {
                var key = rawKey?.Trim();
                var value = rawValue?.Trim();
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                if (key.Length > 40)
                {
                    key = key[..40];
                }

                if (value.Length > 80)
                {
                    value = value[..80];
                }

                normalized[key] = value;
            }
        }

        SpeakerNamesJson = JsonSerializer.Serialize(normalized);
        UpdatedAt = DateTime.UtcNow;
    }

    public IReadOnlyList<VideoAgentMessage> GetAgentMessages()
    {
        try
        {
            return JsonSerializer.Deserialize<List<VideoAgentMessage>>(AgentMessagesJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public VideoAgentMessage AppendAgentMessage(string role, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        var messages = GetAgentMessages().ToList();
        var item = new VideoAgentMessage(
            $"msg_{Guid.NewGuid():N}",
            role.Trim().ToLowerInvariant(),
            content.Trim(),
            DateTime.UtcNow);

        messages.Add(item);
        AgentMessagesJson = JsonSerializer.Serialize(messages);
        UpdatedAt = DateTime.UtcNow;
        return item;
    }

    public IReadOnlyList<VideoAgentQuestionBatch> GetQuestionBatches()
    {
        try
        {
            return JsonSerializer.Deserialize<List<VideoAgentQuestionBatch>>(PendingQuestionsJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public VideoAgentQuestionBatch AddQuestionBatch(string? contextSummary, IReadOnlyList<VideoAgentQuestion> questions)
    {
        if (questions is null || questions.Count == 0)
        {
            throw new ArgumentException("At least one question is required.", nameof(questions));
        }

        var batches = GetQuestionBatches().ToList();
        var batch = new VideoAgentQuestionBatch(
            Guid.NewGuid(),
            string.IsNullOrWhiteSpace(contextSummary) ? null : contextSummary.Trim(),
            questions,
            false,
            null,
            DateTime.UtcNow,
            null);

        batches.Add(batch);
        PendingQuestionsJson = JsonSerializer.Serialize(batches);
        if (Status == VideoProjectStatus.ReadyForReview || Status == VideoProjectStatus.Transcribed)
        {
            Status = VideoProjectStatus.Editing;
        }
        UpdatedAt = DateTime.UtcNow;
        return batch;
    }

    public VideoAgentQuestionBatch? MarkQuestionBatchAnswered(Guid batchId, IReadOnlyList<VideoAgentQuestionAnswer> answers)
    {
        var batches = GetQuestionBatches().ToList();
        var idx = batches.FindIndex(b => b.BatchId == batchId);
        if (idx < 0)
        {
            return null;
        }

        var updated = batches[idx] with
        {
            IsAnswered = true,
            Answers = answers,
            AnsweredAt = DateTime.UtcNow
        };
        batches[idx] = updated;
        PendingQuestionsJson = JsonSerializer.Serialize(batches);
        UpdatedAt = DateTime.UtcNow;
        return updated;
    }

    private static string SerializeTags(IEnumerable<string>? tags)
    {
        if (tags is null)
        {
            return "[]";
        }

        var normalized = tags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return JsonSerializer.Serialize(normalized);
    }

    private static string? NormalizeDescription(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        return normalized.Length > MaxDescriptionLength ? normalized[..MaxDescriptionLength] : normalized;
    }

    private static string TruncateStatus(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length > 1000 ? trimmed[..1000] : trimmed;
    }
}
