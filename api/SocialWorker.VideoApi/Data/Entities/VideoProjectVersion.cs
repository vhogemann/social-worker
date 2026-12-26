using System.Text.Json;
using SocialWorker.VideoApi.Features.Agent;

namespace SocialWorker.VideoApi.Data.Entities;

public class VideoProjectVersion
{
    protected VideoProjectVersion()
    {
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? SourceVersionId { get; private set; }
    public int? SourceEdlRevision { get; private set; }
    public bool IsPrimary { get; private set; }
    public int VersionIndex { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public VideoVersionKind Kind { get; private set; }
    public string? GoalPrompt { get; private set; }
    public VideoAspectRatio AspectRatio { get; private set; }
    public VideoFramingMode FramingMode { get; private set; }
    public int TargetDurationSeconds { get; private set; }
    public VideoVersionStatus Status { get; private set; }
    public string? StatusMessage { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? CurrentEdlJson { get; private set; }
    public int CurrentEdlRevision { get; private set; }
    public int? RenderedEdlRevision { get; private set; }
    public string? OutputVideoPath { get; private set; }
    public double? OutputDurationSeconds { get; private set; }
    public string? CurrentRenderJobId { get; private set; }
    public int RenderProgressPercent { get; private set; }
    public string? RenderEncoder { get; private set; }
    public string TagsJson { get; private set; } = "[]";
    public string AgentMessagesJson { get; private set; } = "[]";
    public string PendingQuestionsJson { get; private set; } = "[]";
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public VideoProject? Project { get; private set; }
    public VideoProjectVersion? SourceVersion { get; private set; }
    public ICollection<VideoEdlRevision> EdlRevisions { get; private set; } = new List<VideoEdlRevision>();

    public static VideoProjectVersion Create(
        Guid projectId,
        int versionIndex,
        string title,
        VideoVersionKind kind = VideoVersionKind.Short,
        VideoAspectRatio aspectRatio = VideoAspectRatio.Portrait9x16,
        VideoFramingMode framingMode = VideoFramingMode.Crop,
        int targetDurationSeconds = 60,
        string? goalPrompt = null,
        IEnumerable<string>? tags = null,
        Guid? sourceVersionId = null,
        int? sourceEdlRevision = null,
        bool isPrimary = false,
        Guid? explicitId = null,
        string? description = null)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException("ProjectId is required.", nameof(projectId));
        }

        if (versionIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(versionIndex), "VersionIndex must be at least 1.");
        }

        if (targetDurationSeconds < 5 || targetDurationSeconds > 14400)
        {
            throw new ArgumentOutOfRangeException(nameof(targetDurationSeconds), "Target duration must be between 5 and 14400 seconds.");
        }

        var normalizedTitle = string.IsNullOrWhiteSpace(title)
            ? (isPrimary ? "Main Edit" : $"Version {versionIndex}")
            : title.Trim();
        if (normalizedTitle.Length > 200)
        {
            normalizedTitle = normalizedTitle[..200];
        }

        var now = DateTime.UtcNow;
        return new VideoProjectVersion
        {
            Id = explicitId.HasValue && explicitId.Value != Guid.Empty ? explicitId.Value : Guid.NewGuid(),
            ProjectId = projectId,
            SourceVersionId = sourceVersionId,
            SourceEdlRevision = sourceEdlRevision,
            IsPrimary = isPrimary,
            VersionIndex = versionIndex,
            Title = normalizedTitle,
            Description = NormalizeDescription(description),
            Kind = isPrimary ? VideoVersionKind.Main : kind,
            GoalPrompt = string.IsNullOrWhiteSpace(goalPrompt) ? null : goalPrompt.Trim(),
            AspectRatio = aspectRatio,
            FramingMode = framingMode,
            TargetDurationSeconds = targetDurationSeconds,
            Status = VideoVersionStatus.Draft,
            StatusMessage = "Version created.",
            TagsJson = SerializeTags(tags),
            AgentMessagesJson = "[]",
            PendingQuestionsJson = "[]",
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static VideoProjectVersion CreatePrimaryFromProject(VideoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        var mappedStatus = project.Status switch
        {
            VideoProjectStatus.Editing => VideoVersionStatus.Editing,
            VideoProjectStatus.ReadyForReview => VideoVersionStatus.ReadyForReview,
            VideoProjectStatus.Rendering => VideoVersionStatus.Rendering,
            VideoProjectStatus.Rendered => VideoVersionStatus.Rendered,
            VideoProjectStatus.Failed => VideoVersionStatus.Failed,
            _ => string.IsNullOrWhiteSpace(project.CurrentEdlJson)
                ? VideoVersionStatus.Draft
                : VideoVersionStatus.ReadyForReview
        };

        return new VideoProjectVersion
        {
            Id = project.Id,
            ProjectId = project.Id,
            SourceVersionId = null,
            SourceEdlRevision = null,
            IsPrimary = true,
            VersionIndex = 1,
            Title = "Main Edit",
            Description = project.Description,
            Kind = VideoVersionKind.Main,
            GoalPrompt = project.GoalPrompt,
            AspectRatio = project.AspectRatio,
            FramingMode = project.FramingMode,
            TargetDurationSeconds = project.TargetDurationSeconds,
            Status = mappedStatus,
            StatusMessage = project.StatusMessage,
            ErrorMessage = project.ErrorMessage,
            CurrentEdlJson = project.CurrentEdlJson,
            CurrentEdlRevision = project.CurrentEdlRevision,
            RenderedEdlRevision = !string.IsNullOrWhiteSpace(project.OutputVideoPath) && project.CurrentEdlRevision > 0
                ? project.CurrentEdlRevision
                : null,
            OutputVideoPath = project.OutputVideoPath,
            OutputDurationSeconds = project.OutputDurationSeconds,
            CurrentRenderJobId = project.CurrentRenderJobId,
            RenderProgressPercent = project.RenderProgressPercent,
            RenderEncoder = project.RenderEncoder,
            TagsJson = project.TagsJson,
            AgentMessagesJson = project.AgentMessagesJson,
            PendingQuestionsJson = project.PendingQuestionsJson,
            CreatedAt = project.CreatedAt,
            UpdatedAt = project.UpdatedAt,
            CompletedAt = project.CompletedAt
        };
    }

    public void UpdateMetadata(
        string? title,
        VideoVersionKind? kind,
        string? goalPrompt,
        VideoAspectRatio? aspectRatio,
        VideoFramingMode? framingMode,
        int? targetDurationSeconds,
        IEnumerable<string>? tags,
        int? sourceWidth = null,
        int? sourceHeight = null,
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

        if (kind.HasValue && !IsPrimary)
        {
            Kind = kind.Value;
        }

        if (goalPrompt is not null)
        {
            GoalPrompt = string.IsNullOrWhiteSpace(goalPrompt) ? null : goalPrompt.Trim();
        }

        if (aspectRatio.HasValue)
        {
            AspectRatio = aspectRatio.Value == VideoAspectRatio.Auto
                ? ResolveAspectRatioFromDimensions(sourceWidth, sourceHeight)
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

        if (tags is not null)
        {
            TagsJson = SerializeTags(tags);
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void ApplyGeneratedMetadata(string? title, string? description, bool overwriteTitle = false)
    {
        if (!IsPrimary && !string.IsNullOrWhiteSpace(title)
            && (overwriteTitle || string.IsNullOrWhiteSpace(Title) || Title.StartsWith("Version ", StringComparison.OrdinalIgnoreCase)))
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

    public void ResolveAspectRatioIfAuto(int? width, int? height)
    {
        if (AspectRatio == VideoAspectRatio.Auto)
        {
            AspectRatio = ResolveAspectRatioFromDimensions(width, height);
            UpdatedAt = DateTime.UtcNow;
        }
    }

    public void ApplyEdlRevision(string edlJson, int revisionNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(edlJson);
        if (revisionNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(revisionNumber), "RevisionNumber must be positive.");
        }

        CurrentEdlJson = edlJson;
        CurrentEdlRevision = revisionNumber;
        if (Status == VideoVersionStatus.Draft || Status == VideoVersionStatus.Rendered || Status == VideoVersionStatus.Failed)
        {
            Status = VideoVersionStatus.ReadyForReview;
            StatusMessage = "EDL updated and ready for review.";
            ErrorMessage = null;
        }

        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkQueuedForRender(string? statusMessage = null)
    {
        Status = VideoVersionStatus.Rendering;
        RenderProgressPercent = 0;
        StatusMessage = TruncateStatus(string.IsNullOrWhiteSpace(statusMessage) ? "Queued for final FFmpeg render." : statusMessage);
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkRendering(string renderJobId, string encoder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(renderJobId);
        CurrentRenderJobId = renderJobId;
        RenderEncoder = encoder;
        RenderProgressPercent = 0;
        Status = VideoVersionStatus.Rendering;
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

    public void MarkRendered(string outputVideoPath, double outputDurationSeconds, int renderedEdlRevision, string? encoder = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputVideoPath);
        OutputVideoPath = outputVideoPath;
        OutputDurationSeconds = outputDurationSeconds;
        RenderedEdlRevision = renderedEdlRevision;
        if (!string.IsNullOrWhiteSpace(encoder))
        {
            RenderEncoder = encoder;
        }

        RenderProgressPercent = 100;
        Status = VideoVersionStatus.Rendered;
        StatusMessage = "Final video rendered and ready.";
        ErrorMessage = null;
        var now = DateTime.UtcNow;
        CompletedAt = now;
        UpdatedAt = now;
    }

    public void MarkFailed(string errorMessage)
    {
        Status = VideoVersionStatus.Failed;
        ErrorMessage = errorMessage;
        StatusMessage = TruncateStatus(errorMessage);
        UpdatedAt = DateTime.UtcNow;
    }

    public bool IsRenderStale()
        => !string.IsNullOrWhiteSpace(OutputVideoPath)
           && RenderedEdlRevision.HasValue
           && CurrentEdlRevision > RenderedEdlRevision.Value;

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
        if (Status == VideoVersionStatus.ReadyForReview || Status == VideoVersionStatus.Draft)
        {
            Status = VideoVersionStatus.Editing;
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
        return normalized.Length > VideoProject.MaxDescriptionLength
            ? normalized[..VideoProject.MaxDescriptionLength]
            : normalized;
    }

    private static string TruncateStatus(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length > 1000 ? trimmed[..1000] : trimmed;
    }
}
