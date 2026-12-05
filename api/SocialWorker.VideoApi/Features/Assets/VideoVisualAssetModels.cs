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
    ChartDatasourceSpec? Datasource = null);

public sealed record GenerateVideoDiagramRequest(
    string Code,
    string? Title = null,
    string? Subtitle = null,
    string Theme = "dark",
    string? AspectRatio = null,
    bool CardStyle = true);

public sealed record GenerateVideoImageRequest(
    string Prompt,
    string? Title = null,
    string? Model = null,
    string? AspectRatio = null);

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
    string? Title = null);

public sealed record ImportVideoImageRequest(
    string Url,
    string? Title = null,
    bool FormatToAspectRatio = false,
    string? AspectRatio = null,
    string FitMode = "blur_padding");

public sealed record RenderVideoCodeBlockRequest(
    string Code,
    string? Language = null,
    string? Title = null,
    string Theme = "Dark");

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
