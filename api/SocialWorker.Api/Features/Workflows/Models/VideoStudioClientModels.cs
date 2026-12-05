namespace SocialWorker.Api.Features.Workflows.Models;

public sealed class VideoStudioClientOptions
{
    public const string SectionName = "VideoStudio";

    public string BaseUrl { get; set; } = "http://localhost:8105";
    public string InternalServiceKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed record VideoStudioRenderedProjectDto(
    Guid ProjectId,
    Guid UserId,
    string Title,
    string? OutputVideoPath,
    double? OutputDurationSeconds,
    IReadOnlyList<string> Tags,
    DateTime? CompletedAt);

public sealed record VideoStudioPackageAssetDto(
    Guid AssetId,
    string Kind,
    string Title,
    string FilePath,
    int Width,
    int Height);

public sealed record VideoStudioTranscriptSegmentDto(
    int Id,
    double Start,
    double End,
    string Text);

public sealed record VideoStudioPackageDto(
    Guid ProjectId,
    Guid UserId,
    string Title,
    string Status,
    string? Language,
    IReadOnlyList<string> Tags,
    string TranscriptText,
    IReadOnlyList<VideoStudioTranscriptSegmentDto> TranscriptSegments,
    IReadOnlyList<VideoStudioPackageAssetDto> VisualAssets,
    string? OutputVideoPath,
    double? OutputDurationSeconds,
    string? ProxyVideoPath,
    DateTime? CompletedAt);

public sealed record VideoStudioSourceConfig(
    List<string>? RequiredTags = null,
    bool AttachVisualAssets = true);

public sealed record WorkflowVideoReadyPayload(
    Guid VideoProjectId,
    Guid UserId,
    string Title,
    string? OutputVideoPath,
    double? OutputDurationSeconds);
