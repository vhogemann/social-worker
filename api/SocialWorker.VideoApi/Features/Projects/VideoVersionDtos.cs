using System.Text.Json;
using System.Text.Json.Serialization;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Projects;

public sealed record CreateVideoVersionRequest(
    string Title,
    VideoVersionKind Kind = VideoVersionKind.Short,
    Guid? SourceVersionId = null,
    VideoAspectRatio? AspectRatio = null,
    VideoFramingMode? FramingMode = null,
    int? TargetDurationSeconds = null,
    string? GoalPrompt = null,
    List<string>? Tags = null,
    List<string>? SegmentIds = null,
    double? SourceTimelineStart = null,
    double? SourceTimelineEnd = null,
    List<VideoEdlSegment>? ExplicitSegments = null,
    bool IncludeOverlays = true,
    bool IncludeTextOverlays = true,
    bool? EnableWordHighlightCaptions = null,
    string? InitialAssistantNote = null,
    string? Description = null);

public sealed record UpdateVideoVersionRequest(
    string? Title = null,
    VideoVersionKind? Kind = null,
    string? GoalPrompt = null,
    VideoAspectRatio? AspectRatio = null,
    VideoFramingMode? FramingMode = null,
    int? TargetDurationSeconds = null,
    List<string>? Tags = null,
    string? Description = null);

public sealed record BatchRenderRequest(
    List<Guid>? VersionIds = null,
    bool IncludeUpToDate = false);

public sealed record VersionRenderQueuedResponse(
    Guid TaskId,
    Guid VersionId,
    VideoVersionSummaryDto Version);

public sealed record BatchRenderResponse(
    IReadOnlyList<VersionRenderQueuedResponse> Queued,
    IReadOnlyList<Guid> SkippedVersionIds);

public sealed record VideoVersionSummaryDto(
    Guid Id,
    Guid ProjectId,
    Guid? SourceVersionId,
    int? SourceEdlRevision,
    bool ParentUpdatedSinceFork,
    bool IsPrimary,
    int VersionIndex,
    string Title,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoVersionKind Kind,
    string? GoalPrompt,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoAspectRatio AspectRatio,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoFramingMode FramingMode,
    int TargetDurationSeconds,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoVersionStatus Status,
    string? StatusMessage,
    string? ErrorMessage,
    int CurrentEdlRevision,
    int? RenderedEdlRevision,
    bool NeedsReRender,
    double EstimatedDurationSeconds,
    double? OutputDurationSeconds,
    int RenderProgressPercent,
    string? RenderEncoder,
    string? SignedOutputUrl,
    string? SignedSubtitlesUrl,
    IReadOnlyList<string> Tags,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt,
    string? Description = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public VideoVersionSummaryDto(
        VideoProjectVersion version,
        ISignedMediaUrlService urlService,
        bool hasAnyTranscript,
        int? parentCurrentEdlRevision,
        string? videosRootPath = null)
        : this(
            version.Id,
            version.ProjectId,
            version.SourceVersionId,
            version.SourceEdlRevision,
            version.SourceEdlRevision.HasValue
                && parentCurrentEdlRevision.HasValue
                && parentCurrentEdlRevision.Value > version.SourceEdlRevision.Value,
            version.IsPrimary,
            version.VersionIndex,
            version.Title,
            version.Kind,
            version.GoalPrompt,
            version.AspectRatio,
            version.FramingMode,
            version.TargetDurationSeconds,
            version.Status,
            version.StatusMessage,
            version.ErrorMessage,
            version.CurrentEdlRevision,
            version.RenderedEdlRevision,
            version.IsRenderStale(),
            ComputeEstimatedDuration(version.CurrentEdlJson),
            version.OutputDurationSeconds,
            version.RenderProgressPercent,
            version.RenderEncoder,
            !string.IsNullOrWhiteSpace(version.OutputVideoPath)
                ? urlService.BuildSignedVersionOutputUrl(version.ProjectId, version.Id)
                : null,
            ResolveSignedSubtitlesUrl(version, urlService, hasAnyTranscript, videosRootPath),
            version.GetTags(),
            version.CreatedAt,
            version.UpdatedAt,
            version.CompletedAt,
            version.Description)
    {
    }

    private static double ComputeEstimatedDuration(string? edlJson)
    {
        if (string.IsNullOrWhiteSpace(edlJson))
        {
            return 0;
        }

        try
        {
            var edl = JsonSerializer.Deserialize<VideoEdl>(edlJson, JsonOptions);
            if (edl is null || edl.Segments.Count == 0)
            {
                return 0;
            }

            return Math.Round(edl.Segments.Sum(s => Math.Max(0, s.SourceEnd - s.SourceStart)), 3);
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    private static string? ResolveSignedSubtitlesUrl(
        VideoProjectVersion version,
        ISignedMediaUrlService urlService,
        bool hasAnyTranscript,
        string? videosRootPath)
    {
        var hasEdl = !string.IsNullOrWhiteSpace(version.CurrentEdlJson);
        if (hasEdl && hasAnyTranscript)
        {
            return urlService.BuildSignedVersionSubtitlesUrl(version.ProjectId, version.Id);
        }

        if (!string.IsNullOrWhiteSpace(videosRootPath))
        {
            var versionSrt = VideoStoragePathHelper.ResolveSafePath(
                videosRootPath,
                $"projects/{version.ProjectId:D}/versions/{version.Id:D}/output.srt");
            if (File.Exists(versionSrt))
            {
                return urlService.BuildSignedVersionSubtitlesUrl(version.ProjectId, version.Id);
            }

            if (version.IsPrimary)
            {
                var legacySrt = VideoStoragePathHelper.ResolveSafePath(
                    videosRootPath,
                    $"projects/{version.ProjectId:D}/output.srt");
                if (File.Exists(legacySrt))
                {
                    return urlService.BuildSignedVersionSubtitlesUrl(version.ProjectId, version.Id);
                }
            }
        }

        return null;
    }
}
