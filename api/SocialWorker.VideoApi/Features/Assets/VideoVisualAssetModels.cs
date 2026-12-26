using System.Text.Json;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Models;

namespace SocialWorker.VideoApi.Features.Assets;

public sealed record GenerateVideoChartRequest(
    string? Type = null,
    IReadOnlyList<string>? Labels = null,
    IReadOnlyList<ChartDataset>? Datasets = null,
    string? Title = null,
    string? Subtitle = null,
    string Theme = "dark",
    string? AspectRatio = null,
    bool CardStyle = true,
    ChartDatasourceSpec? Datasource = null,
    Guid? VersionId = null);

public sealed record GenerateVideoDiagramRequest(
    string Code,
    string? Title = null,
    string? Subtitle = null,
    string Theme = "dark",
    string? AspectRatio = null,
    bool CardStyle = true,
    Guid? VersionId = null);

public sealed record GenerateVideoImageRequest(
    string Prompt,
    string? Title = null,
    string? Model = null,
    string? AspectRatio = null,
    Guid? VersionId = null);

public sealed record VideoTemplateSlotDto(
    string Name,
    string Type,
    bool Required,
    string? Description);

public sealed record VideoTemplateSummaryDto(
    Guid Id,
    string Name,
    string? Description,
    int Width,
    int Height,
    IReadOnlyList<VideoTemplateSlotDto> Slots);

public sealed record RenderVideoTemplateRequest(
    string TemplateId,
    Dictionary<string, string>? Slots = null,
    string? Title = null,
    Guid? VersionId = null);

public sealed record ImportVideoImageRequest(
    string Url,
    string? Title = null,
    bool FormatToAspectRatio = false,
    string? AspectRatio = null,
    string FitMode = "blur_padding",
    Guid? VersionId = null);

public sealed record UploadVideoImageCommand(
    Stream Content,
    string FileName,
    string ContentType,
    long Length,
    string? Title = null,
    Guid? VersionId = null);

public sealed record RenderVideoCodeBlockRequest(
    string Code,
    string? Language = null,
    string? Title = null,
    string Theme = "Dark",
    Guid? VersionId = null);

public sealed record PreviewLinkMetadataRequest(string Url);

public sealed record LinkMetadataPreviewDto(
    string Url,
    string Domain,
    string? SiteName,
    string? Title,
    string? Description,
    string? ImageUrl,
    string? PublishedDate,
    bool FetchSucceeded,
    string? Warning);

public sealed record RenderVideoLinkCardRequest(
    string Url,
    string? Headline = null,
    string? Excerpt = null,
    string? HighlightQuote = null,
    string? SiteName = null,
    string? PublishedDate = null,
    string? Badge = null,
    string? ImageUrl = null,
    string Layout = "large",
    string Theme = "dark",
    string? Title = null,
    Guid? VersionId = null);

public sealed record RenderVideoMotionGraphicRequest(
    string PresetId,
    Dictionary<string, JsonElement>? Props = null,
    string? Title = null,
    double? DurationSeconds = null,
    string Theme = "dark",
    string? AccentColor = null,
    string? AspectRatio = null,
    Guid? VersionId = null);

public sealed record VideoAssetInspectionResult(
    Guid AssetId,
    string Title,
    VideoVisualAssetKind Kind,
    int Width,
    int Height,
    string MimeType,
    string Base64Data,
    AssetDisplayHint DisplayHint);

public sealed record VideoAssetDeleteResult
{
    private VideoAssetDeleteResult(bool isSuccess, bool isNotFound, string? error)
    {
        IsSuccess = isSuccess;
        IsNotFound = isNotFound;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsNotFound { get; }
    public string? Error { get; }

    public static VideoAssetDeleteResult Ok() => new(true, false, null);
    public static VideoAssetDeleteResult NotFound(string error) => new(false, true, error);
    public static VideoAssetDeleteResult Fail(string error) => new(false, false, error);
}

public sealed record VisualAssetOperationResult
{
    private VisualAssetOperationResult(
        bool isSuccess,
        bool isNotFound,
        VideoVisualAssetDto? asset,
        string? filePath,
        string? error,
        VideoAspectRatio projectAspectRatio)
    {
        IsSuccess = isSuccess;
        IsNotFound = isNotFound;
        Asset = asset;
        FilePath = filePath;
        Error = error;
        ProjectAspectRatio = projectAspectRatio;
    }

    public bool IsSuccess { get; }
    public bool IsNotFound { get; }
    public VideoVisualAssetDto? Asset { get; }
    public string? FilePath { get; }
    public string? Error { get; }
    public VideoAspectRatio ProjectAspectRatio { get; }

    public static VisualAssetOperationResult Ok(
        VideoVisualAssetDto asset,
        string filePath,
        VideoAspectRatio projectAspectRatio = VideoAspectRatio.Landscape16x9)
        => new(true, false, asset, filePath, null, projectAspectRatio);

    public static VisualAssetOperationResult NotFound(string error)
        => new(false, true, null, null, error, VideoAspectRatio.Landscape16x9);

    public static VisualAssetOperationResult Fail(string error)
        => new(false, false, null, null, error, VideoAspectRatio.Landscape16x9);
}
