using System.Text.Json.Serialization;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Projects;

public sealed record CreateVideoProjectRequest(
    string Title,
    string? GoalPrompt = null,
    VideoAspectRatio AspectRatio = VideoAspectRatio.Auto,
    VideoFramingMode FramingMode = VideoFramingMode.Crop,
    int TargetDurationSeconds = 600,
    string? Language = null,
    List<string>? Tags = null,
    string? Description = null);

public sealed record UpdateVideoProjectRequest(
    string? Title = null,
    string? GoalPrompt = null,
    VideoAspectRatio? AspectRatio = null,
    VideoFramingMode? FramingMode = null,
    int? TargetDurationSeconds = null,
    string? Language = null,
    List<string>? Tags = null,
    string? Description = null);

public sealed record UpdateEdlRequest(
    VideoEdl Edl,
    string? Summary = null);

public sealed record TriggerRenderRequest(
    int? RevisionNumber = null);

public sealed record RebuildBaselineRequest(
    double? MinWordGapSeconds = null,
    int? LeadPadMs = null,
    int? TrailPadMs = null);

public sealed record UpdateVideoClipRequest(
    string Title);

public sealed record UpdateSpeakerNamesRequest(
    Dictionary<string, string> SpeakerNames);

public sealed record RenderQueuedResponse(
    Guid TaskId,
    VideoProjectSummaryDto Project);

public sealed record VideoProjectSummaryDto(
    Guid Id,
    Guid UserId,
    string Title,
    string? GoalPrompt,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoAspectRatio AspectRatio,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoFramingMode FramingMode,
    int TargetDurationSeconds,
    string? Language,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoProjectStatus Status,
    string? StatusMessage,
    string? ErrorMessage,
    double? SourceDurationSeconds,
    int? SourceWidth,
    int? SourceHeight,
    double? SourceFps,
    double? OutputDurationSeconds,
    int RenderProgressPercent,
    string? RenderEncoder,
    int CurrentEdlRevision,
    IReadOnlyList<string> Tags,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt,
    int VersionCount = 1,
    int RenderedVersionCount = 0,
    bool HasActiveRender = false,
    string? Description = null)
{
    public VideoProjectSummaryDto(VideoProject project)
        : this(
            project.Id,
            project.UserId,
            project.Title,
            project.GoalPrompt,
            project.AspectRatio,
            project.FramingMode,
            project.TargetDurationSeconds,
            project.Language,
            project.Status,
            project.StatusMessage,
            project.ErrorMessage,
            project.SourceDurationSeconds,
            project.SourceWidth,
            project.SourceHeight,
            project.SourceFps,
            project.OutputDurationSeconds,
            project.RenderProgressPercent,
            project.RenderEncoder,
            project.CurrentEdlRevision,
            project.GetTags(),
            project.CreatedAt,
            project.UpdatedAt,
            project.CompletedAt,
            project.Versions.Count > 0 ? project.Versions.Count : 1,
            project.Versions.Count > 0
                ? project.Versions.Count(v => v.Status == VideoVersionStatus.Rendered && !string.IsNullOrWhiteSpace(v.OutputVideoPath))
                : (!string.IsNullOrWhiteSpace(project.OutputVideoPath) && project.Status == VideoProjectStatus.Rendered ? 1 : 0),
            project.Versions.Count > 0
                ? project.Versions.Any(v => v.Status == VideoVersionStatus.Rendering)
                : project.Status == VideoProjectStatus.Rendering,
            project.Description)
    {
    }
}

public sealed record VideoVisualAssetDto(
    Guid Id,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoVisualAssetKind Kind,
    string Title,
    string SignedUrl,
    int Width,
    int Height,
    DateTime CreatedAt,
    string MimeType = "image/png",
    double? DurationSeconds = null,
    string? PosterSignedUrl = null)
{
    public VideoVisualAssetDto(VideoVisualAsset asset, ISignedMediaUrlService urlService)
        : this(
            asset.Id,
            asset.Kind,
            asset.Title,
            urlService.BuildSignedAssetUrl(asset.ProjectId, asset.Id),
            asset.Width,
            asset.Height,
            asset.CreatedAt,
            asset.MimeType,
            asset.DurationSeconds,
            !string.IsNullOrWhiteSpace(asset.PosterFilePath)
                ? urlService.BuildSignedAssetPosterUrl(asset.ProjectId, asset.Id)
                : null)
    {
    }
}

public sealed record VideoEdlRevisionDto(
    Guid Id,
    int RevisionNumber,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoEdlRevisionAuthor Author,
    string? Summary,
    VideoEdl? Edl,
    double EstimatedDurationSeconds,
    DateTime CreatedAt)
{
    public VideoEdlRevisionDto(VideoEdlRevision rev, VideoEdl? parsedEdl)
        : this(
            rev.Id,
            rev.RevisionNumber,
            rev.Author,
            rev.Summary,
            parsedEdl,
            rev.EstimatedDurationSeconds,
            rev.CreatedAt)
    {
    }
}

public sealed record VideoSourceClipDto(
    Guid Id,
    int ClipIndex,
    string Title,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoSourceClipStatus Status,
    string? StatusMessage,
    string? ErrorMessage,
    double? DurationSeconds,
    int? Width,
    int? Height,
    double? Fps,
    string? SignedProxyUrl,
    IReadOnlyList<SilenceIntervalDto> SilenceIntervals,
    IReadOnlyList<double> WaveformPeaks,
    TranscriptDocumentDto? Transcript,
    IReadOnlyList<RetakeClusterHint> RetakeClusters,
    DateTime CreatedAt);

public sealed record VideoProjectDetailDto(
    VideoProjectSummaryDto Project,
    VideoEdl? CurrentEdl,
    IReadOnlyList<SilenceIntervalDto> SilenceIntervals,
    IReadOnlyList<double> WaveformPeaks,
    TranscriptDocumentDto? Transcript,
    IReadOnlyList<RetakeClusterHint> RetakeClusters,
    string? SignedProxyUrl,
    string? SignedOutputUrl,
    IReadOnlyList<VideoVisualAssetDto> VisualAssets,
    IReadOnlyList<VideoEdlRevisionDto> Revisions,
    IReadOnlyList<VideoSourceClipDto>? SourceClips = null,
    string? SignedSubtitlesUrl = null,
    Guid? ActiveVersionId = null,
    IReadOnlyList<VideoVersionSummaryDto>? Versions = null,
    IReadOnlyDictionary<string, string>? SpeakerNames = null);

public sealed record VideoPackageAssetDto(
    Guid AssetId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoVisualAssetKind Kind,
    string Title,
    string FilePath,
    int Width,
    int Height,
    string MimeType = "image/png",
    string? PosterFilePath = null);

public sealed record VideoPackageDto(
    Guid ProjectId,
    Guid UserId,
    string Title,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoProjectStatus Status,
    string? Language,
    IReadOnlyList<string> Tags,
    string TranscriptText,
    IReadOnlyList<TranscriptSegmentDto> TranscriptSegments,
    IReadOnlyList<VideoPackageAssetDto> VisualAssets,
    string? OutputVideoPath,
    double? OutputDurationSeconds,
    string? ProxyVideoPath,
    DateTime? CompletedAt,
    Guid? VersionId = null,
    string? VersionTitle = null,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoAspectRatio AspectRatio = VideoAspectRatio.Landscape16x9,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoVersionKind VersionKind = VideoVersionKind.Main,
    bool IsPrimary = true,
    string? Description = null);

public sealed record InternalRenderedProjectItemDto(
    Guid ProjectId,
    Guid UserId,
    string Title,
    string? OutputVideoPath,
    double? OutputDurationSeconds,
    IReadOnlyList<string> Tags,
    DateTime? CompletedAt,
    Guid? VersionId = null,
    string? VersionTitle = null,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoAspectRatio AspectRatio = VideoAspectRatio.Landscape16x9,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoVersionKind VersionKind = VideoVersionKind.Main,
    bool IsPrimary = true,
    string? Description = null);

public sealed record VideoOperationResult<T>
{
    private VideoOperationResult(bool isSuccess, bool isNotFound, T? value, string? error)
    {
        IsSuccess = isSuccess;
        IsNotFound = isNotFound;
        Value = value;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsNotFound { get; }
    public T? Value { get; }
    public string? Error { get; }

    public static VideoOperationResult<T> Ok(T value) => new(true, false, value, null);
    public static VideoOperationResult<T> NotFound(string error) => new(false, true, default, error);
    public static VideoOperationResult<T> Fail(string error) => new(false, false, default, error);
}
