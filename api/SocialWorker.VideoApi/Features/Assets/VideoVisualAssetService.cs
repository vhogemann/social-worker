using System.Buffers.Binary;
using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.CodeImages;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Models;
using SocialWorker.VisualClients.LinkPreviews.Services;
using SocialWorker.VisualClients.MotionEngine;
using SocialWorker.VisualClients.OpenRouter;

namespace SocialWorker.VideoApi.Features.Assets;

public interface IVideoVisualAssetService
{
    IReadOnlyList<DatasourceDescriptor> ListChartDatasources();

    Task<VisualAssetOperationResult> GenerateChartAsync(
        Guid userId,
        Guid projectId,
        GenerateVideoChartRequest request,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> GenerateDiagramAsync(
        Guid userId,
        Guid projectId,
        GenerateVideoDiagramRequest request,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> GenerateImageAsync(
        Guid userId,
        Guid projectId,
        GenerateVideoImageRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<VideoTemplateSummaryDto>> ListTemplatesAsync(
        Guid userId,
        string? search = null,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> RenderTemplateAsync(
        Guid userId,
        Guid projectId,
        RenderVideoTemplateRequest request,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> ImportImageFromUrlAsync(
        Guid userId,
        Guid projectId,
        ImportVideoImageRequest request,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> UploadImageAsync(
        Guid userId,
        Guid projectId,
        UploadVideoImageCommand command,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> RenderCodeBlockAsync(
        Guid userId,
        Guid projectId,
        RenderVideoCodeBlockRequest request,
        CancellationToken ct = default);

    Task<VideoOperationResult<LinkMetadataPreviewDto>> PreviewLinkMetadataAsync(
        string url,
        CancellationToken ct = default);

    Task<VisualAssetOperationResult> RenderLinkCardAsync(
        Guid userId,
        Guid projectId,
        RenderVideoLinkCardRequest request,
        CancellationToken ct = default);

    Task<IReadOnlyList<MotionPresetDescriptor>> ListMotionPresetsAsync(
        CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<MotionPresetDescriptor>>([]);

    Task<VisualAssetOperationResult> GenerateMotionGraphicAsync(
        Guid userId,
        Guid projectId,
        RenderVideoMotionGraphicRequest request,
        CancellationToken ct = default)
        => Task.FromResult(VisualAssetOperationResult.Fail("Motion graphics engine is not configured."));

    Task<VideoOperationResult<VideoAssetInspectionResult>> InspectAssetAsync(
        Guid userId,
        Guid projectId,
        Guid assetId,
        int maxDimension = 512,
        CancellationToken ct = default);

    Task<VideoOperationResult<VideoAssetInspectionResult>> InspectAssetAsync(
        Guid userId,
        Guid projectId,
        Guid assetId,
        int maxDimension,
        Guid? versionId,
        CancellationToken ct = default)
        => InspectAssetAsync(userId, projectId, assetId, maxDimension, ct);

    Task<VideoAssetDeleteResult> DeleteAssetAsync(
        Guid userId,
        Guid projectId,
        Guid assetId,
        CancellationToken ct = default);
}

public sealed class VideoVisualAssetService : IVideoVisualAssetService
{
    private const int MaxImportedImageBytes = 20 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly VideoStudioDbContext _db;
    private readonly IImageEngineClient _imageEngine;
    private readonly IChartDatasourceOrchestrator _datasourceOrchestrator;
    private readonly IImageGenerationClient _imageGenerationClient;
    private readonly ISignedMediaUrlService _signedUrlService;
    private readonly IVideoLlmCredentialsResolver _credentialsResolver;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly CodeImageRenderer _codeRenderer;
    private readonly ILinkPreviewMetadataFetcher? _linkPreviewFetcher;
    private readonly IMotionEngineClient? _motionEngineClient;
    private readonly VideoStudioOptions _studioOptions;
    private readonly ILogger<VideoVisualAssetService> _logger;

    public VideoVisualAssetService(
        VideoStudioDbContext db,
        IImageEngineClient imageEngine,
        IChartDatasourceOrchestrator datasourceOrchestrator,
        IImageGenerationClient imageGenerationClient,
        ISignedMediaUrlService signedUrlService,
        IVideoLlmCredentialsResolver credentialsResolver,
        IHttpClientFactory httpClientFactory,
        CodeImageRenderer codeRenderer,
        IOptions<VideoStudioOptions> studioOptions,
        ILogger<VideoVisualAssetService> logger,
        ILinkPreviewMetadataFetcher? linkPreviewFetcher = null,
        IMotionEngineClient? motionEngineClient = null)
    {
        _db = db;
        _imageEngine = imageEngine;
        _datasourceOrchestrator = datasourceOrchestrator;
        _imageGenerationClient = imageGenerationClient;
        _signedUrlService = signedUrlService;
        _credentialsResolver = credentialsResolver;
        _httpClientFactory = httpClientFactory;
        _codeRenderer = codeRenderer;
        _studioOptions = studioOptions.Value;
        _logger = logger;
        _linkPreviewFetcher = linkPreviewFetcher;
        _motionEngineClient = motionEngineClient;
    }

    public async Task<IReadOnlyList<MotionPresetDescriptor>> ListMotionPresetsAsync(CancellationToken ct = default)
    {
        if (_motionEngineClient is null)
        {
            return [];
        }

        try
        {
            return await _motionEngineClient.ListPresetsAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed listing presets from motion-engine.");
            return [];
        }
    }

    public async Task<VisualAssetOperationResult> GenerateMotionGraphicAsync(
        Guid userId,
        Guid projectId,
        RenderVideoMotionGraphicRequest request,
        CancellationToken ct = default)
    {
        if (_motionEngineClient is null)
        {
            return VisualAssetOperationResult.Fail("Motion graphics engine is not configured.");
        }

        if (string.IsNullOrWhiteSpace(request.PresetId))
        {
            return VisualAssetOperationResult.Fail("presetId is required.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        var effectiveAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
        var aspectLabel = !string.IsNullOrWhiteSpace(request.AspectRatio)
            ? request.AspectRatio.Trim()
            : effectiveAspect == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9";
        if (aspectLabel != "9:16" && aspectLabel != "16:9")
        {
            aspectLabel = effectiveAspect == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9";
        }

        var duration = Math.Clamp(request.DurationSeconds ?? 4.5, 1.0, 15.0);
        var theme = string.Equals(request.Theme, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        var fileId = Guid.NewGuid();
        var assetRelPath = $"projects/{projectId:D}/assets/{fileId:D}.webm";
        var posterRelPath = $"projects/{projectId:D}/assets/{fileId:D}_poster.png";

        MotionRenderResult rendered;
        try
        {
            rendered = await _motionEngineClient.RenderPresetAsync(
                new RenderMotionPresetRequest(
                    PresetId: request.PresetId.Trim(),
                    AspectRatio: aspectLabel,
                    DurationSeconds: duration,
                    Fps: 30,
                    Theme: theme,
                    AccentColor: string.IsNullOrWhiteSpace(request.AccentColor) ? null : request.AccentColor.Trim(),
                    Props: request.Props ?? new Dictionary<string, JsonElement>(),
                    OutputRelativePath: assetRelPath,
                    PosterRelativePath: posterRelPath),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Motion engine failed rendering preset {PresetId} for project {ProjectId}.", request.PresetId, projectId);
            return VisualAssetOperationResult.Fail($"Failed rendering motion graphic: {ex.Message}");
        }

        var title = string.IsNullOrWhiteSpace(request.Title)
            ? $"Motion: {request.PresetId.Trim()}"
            : request.Title.Trim();
        var specJson = JsonSerializer.Serialize(request, JsonOptions);
        var asset = VideoVisualAsset.Create(
            projectId,
            VideoVisualAssetKind.MotionGraphic,
            title,
            rendered.OutputPath,
            rendered.Width,
            rendered.Height,
            specJson,
            mimeType: string.IsNullOrWhiteSpace(rendered.MimeType) ? "video/webm" : rendered.MimeType,
            durationSeconds: rendered.DurationSeconds,
            posterFilePath: rendered.PosterPath);

        _db.VideoVisualAssets.Add(asset);
        await _db.SaveChangesAsync(ct);

        var dto = new VideoVisualAssetDto(asset, _signedUrlService);
        return VisualAssetOperationResult.Ok(dto, asset.FilePath, effectiveAspect);
    }

    public IReadOnlyList<DatasourceDescriptor> ListChartDatasources()
        => _datasourceOrchestrator.ListDatasources();

    public async Task<VisualAssetOperationResult> GenerateChartAsync(
        Guid userId,
        Guid projectId,
        GenerateVideoChartRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
        var chartType = request.Type;
        var labels = request.Labels;
        var datasets = request.Datasets;
        var title = request.Title;
        var subtitle = request.Subtitle;

        if (request.Datasource is not null)
        {
            var resolved = await _datasourceOrchestrator.ResolveAsync(request.Datasource, ct);
            if (!resolved.Success || resolved.Data is null)
            {
                return VisualAssetOperationResult.Fail(resolved.Error ?? "Failed to resolve chart datasource.");
            }

            chartType = string.IsNullOrWhiteSpace(chartType) ? resolved.Data.DefaultChartType : chartType;
            labels = resolved.Data.Labels;
            datasets = resolved.Data.Datasets;
            title = string.IsNullOrWhiteSpace(title) ? resolved.Data.DefaultTitle : title;
            subtitle = string.IsNullOrWhiteSpace(subtitle) ? resolved.Data.DefaultSubtitle : subtitle;
        }

        if (string.IsNullOrWhiteSpace(chartType))
        {
            return VisualAssetOperationResult.Fail("Chart type is required.");
        }

        if (labels is null || labels.Count == 0)
        {
            return VisualAssetOperationResult.Fail("Chart labels cannot be empty.");
        }

        if (datasets is null || datasets.Count == 0)
        {
            return VisualAssetOperationResult.Fail("Chart datasets cannot be empty.");
        }

        var aspect = ResolveAspectRatio(request.AspectRatio, targetProjectAspect);
        var renderRequest = new ChartRenderRequest(
            Type: chartType,
            Labels: labels,
            Datasets: datasets,
            Title: title,
            Subtitle: subtitle,
            Theme: string.IsNullOrWhiteSpace(request.Theme) ? "dark" : request.Theme,
            AspectRatio: aspect,
            CardStyle: request.CardStyle);

        try
        {
            var pngBytes = await _imageEngine.RenderChartAsync(renderRequest, ct);
            var assetTitle = string.IsNullOrWhiteSpace(title) ? $"{chartType} chart" : title.Trim();
            var specJson = JsonSerializer.Serialize(request);
            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.Chart,
                assetTitle,
                pngBytes,
                specJson,
                aspect,
                ct,
                targetAspectRatio: targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed generating chart visual asset for video project {ProjectId}.", projectId);
            return VisualAssetOperationResult.Fail($"Chart generation failed: {ex.Message}");
        }
    }

    public async Task<VisualAssetOperationResult> GenerateDiagramAsync(
        Guid userId,
        Guid projectId,
        GenerateVideoDiagramRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return VisualAssetOperationResult.Fail("Mermaid diagram code is required.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
        var aspect = ResolveAspectRatio(request.AspectRatio, targetProjectAspect);
        var renderRequest = new DiagramRenderRequest(
            Code: request.Code,
            Title: request.Title,
            Subtitle: request.Subtitle,
            Theme: string.IsNullOrWhiteSpace(request.Theme) ? "dark" : request.Theme,
            AspectRatio: aspect,
            CardStyle: request.CardStyle);

        try
        {
            var pngBytes = await _imageEngine.RenderDiagramAsync(renderRequest, ct);
            var assetTitle = string.IsNullOrWhiteSpace(request.Title) ? "Diagram" : request.Title.Trim();
            var specJson = JsonSerializer.Serialize(request);
            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.Diagram,
                assetTitle,
                pngBytes,
                specJson,
                aspect,
                ct,
                targetAspectRatio: targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed generating diagram visual asset for video project {ProjectId}.", projectId);
            return VisualAssetOperationResult.Fail($"Diagram generation failed: {ex.Message}");
        }
    }

    public async Task<VisualAssetOperationResult> GenerateImageAsync(
        Guid userId,
        Guid projectId,
        GenerateVideoImageRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Prompt))
        {
            return VisualAssetOperationResult.Fail("Image generation prompt is required.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        var apiKey = await _credentialsResolver.ResolveOpenRouterApiKeyAsync(userId, ct);

        var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
        var aspect = ResolveAspectRatio(request.AspectRatio, targetProjectAspect);

        try
        {
            var generatedBytes = await _imageGenerationClient.GenerateImageAsync(
                request.Prompt,
                request.Model,
                aspect,
                apiKey,
                ct);

            var finalBytes = generatedBytes;
            var width = 0;
            var height = 0;

            try
            {
                await using var ms = new MemoryStream(generatedBytes);
                var formatted = await _imageEngine.FormatAspectRatioAsync(ms, "image/png", aspect, "blur_padding", ct);
                finalBytes = formatted.Data;
                width = formatted.Width;
                height = formatted.Height;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Failed normalizing generated image aspect ratio for project {ProjectId}; keeping raw image.", projectId);
            }

            var assetTitle = string.IsNullOrWhiteSpace(request.Title)
                ? TruncateTitle(request.Prompt)
                : request.Title.Trim();

            var specJson = JsonSerializer.Serialize(request);
            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.GeneratedImage,
                assetTitle,
                finalBytes,
                specJson,
                aspect,
                ct,
                width,
                height,
                targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed generating AI image asset for video project {ProjectId}.", projectId);
            return VisualAssetOperationResult.Fail($"Image generation failed: {ex.Message}");
        }
    }

    public async Task<IReadOnlyList<VideoTemplateSummaryDto>> ListTemplatesAsync(
        Guid userId,
        string? search = null,
        CancellationToken ct = default)
    {
        try
        {
            var query = _db.Templates
                .AsNoTracking()
                .Where(t => t.UserId == userId);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(t =>
                    t.Name.ToLower().Contains(term)
                    || (t.Description != null && t.Description.ToLower().Contains(term)));
            }

            var rows = await query
                .OrderBy(t => t.Name)
                .ToListAsync(ct);

            return rows
                .Select(t => new VideoTemplateSummaryDto(
                    t.Id,
                    t.Name,
                    t.Description,
                    t.Width,
                    t.Height,
                    ParseTemplateSlots(t.Schema)))
                .ToList();
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "Unable to query shared Templates table for user {UserId}.", userId);
            return [];
        }
    }

    public async Task<VisualAssetOperationResult> RenderTemplateAsync(
        Guid userId,
        Guid projectId,
        RenderVideoTemplateRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.TemplateId))
        {
            return VisualAssetOperationResult.Fail("Template ID or name is required.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        SharedTemplateRecord? template;
        try
        {
            template = await ResolveUserTemplateAsync(userId, request.TemplateId, ct);
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "Unable to query shared Templates table for user {UserId}.", userId);
            return VisualAssetOperationResult.Fail("Template library is unavailable.");
        }

        if (template is null)
        {
            return VisualAssetOperationResult.NotFound($"Template '{request.TemplateId}' not found.");
        }

        var rawSlots = request.Slots ?? new Dictionary<string, string>();
        var inputSlots = NormalizeInputSlots(rawSlots, template.Schema);
        var resolvedSlots = new Dictionary<string, string>();
        var images = new Dictionary<string, (Stream Stream, string FileName, string MimeType)>();
        var streamsToDispose = new List<IDisposable>();

        try
        {
            foreach (var (slotKey, slotValue) in inputSlots)
            {
                if (string.IsNullOrWhiteSpace(slotValue))
                {
                    continue;
                }

                var mediaId = ExtractAssetOrMediaId(slotValue, out var hasExplicitScheme);
                if (mediaId.HasValue && mediaId.Value != Guid.Empty)
                {
                    var attached = await TryAttachAssetOrMediaAsync(
                        project,
                        mediaId.Value,
                        slotKey,
                        images,
                        streamsToDispose,
                        ct);

                    if (attached)
                    {
                        resolvedSlots[slotKey] = slotKey;
                        continue;
                    }

                    if (hasExplicitScheme)
                    {
                        return VisualAssetOperationResult.Fail($"Image asset '{mediaId.Value}' referenced in slot '{slotKey}' could not be found.");
                    }
                }

                resolvedSlots[slotKey] = slotValue;
            }

            await ResolveStaticTemplateImagesAsync(
                project,
                template.Schema,
                images,
                streamsToDispose,
                ct);

            var pngBytes = await _imageEngine.RenderTemplateAsync(
                template.Schema,
                resolvedSlots,
                images,
                ct);

            var assetTitle = string.IsNullOrWhiteSpace(request.Title)
                ? template.Name
                : request.Title.Trim();
            var specJson = JsonSerializer.Serialize(request);
            var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
            var aspect = ResolveAspectRatio(null, targetProjectAspect);

            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.TemplateCard,
                assetTitle,
                pngBytes,
                specJson,
                aspect,
                ct,
                targetAspectRatio: targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed rendering template {TemplateId} for video project {ProjectId}.", template.Id, projectId);
            return VisualAssetOperationResult.Fail($"Template rendering failed: {ex.Message}");
        }
        finally
        {
            foreach (var stream in streamsToDispose)
            {
                try
                {
                    stream.Dispose();
                }
                catch
                {
                }
            }
        }
    }

    public async Task<VisualAssetOperationResult> ImportImageFromUrlAsync(
        Guid userId,
        Guid projectId,
        ImportVideoImageRequest request,
        CancellationToken ct = default)
    {
        if (!SafeExternalUrlValidator.TryValidatePublicHttpUrl(request.Url, out var uri, out var urlError) || uri is null)
        {
            return VisualAssetOperationResult.Fail(urlError ?? "Invalid image URL.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        try
        {
            var client = _httpClientFactory.CreateClient("VideoImageImport");
            using var resp = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return VisualAssetOperationResult.Fail($"Failed to download image: {(int)resp.StatusCode} {resp.ReasonPhrase}");
            }

            var mimeType = resp.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (!mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                return VisualAssetOperationResult.Fail($"URL content is not an image (Content-Type: '{mimeType}').");
            }

            if (resp.Content.Headers.ContentLength is > MaxImportedImageBytes)
            {
                return VisualAssetOperationResult.Fail("Image exceeds the 20 MB download limit.");
            }

            var rawBytes = await ReadCappedBytesAsync(resp.Content, MaxImportedImageBytes, ct);
            if (rawBytes is null)
            {
                return VisualAssetOperationResult.Fail("Image exceeds the 20 MB download limit.");
            }

            await using var ms = new MemoryStream(rawBytes);
            var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
            var targetAspect = ResolveAspectRatio(request.AspectRatio, targetProjectAspect);
            var transformed = request.FormatToAspectRatio
                ? await _imageEngine.FormatAspectRatioAsync(
                    ms,
                    mimeType,
                    targetAspect,
                    string.IsNullOrWhiteSpace(request.FitMode) ? "blur_padding" : request.FitMode.Trim(),
                    ct)
                : await _imageEngine.ResizeImageAsync(ms, mimeType, maxDimension: 1920, ct);

            var assetTitle = string.IsNullOrWhiteSpace(request.Title)
                ? DeriveTitleFromUri(uri)
                : TruncateTitle(request.Title);

            var specJson = JsonSerializer.Serialize(request);
            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.UploadedImage,
                assetTitle,
                transformed.Data,
                specJson,
                targetAspect,
                ct,
                transformed.Width,
                transformed.Height,
                targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed importing image URL {Url} for video project {ProjectId}.", request.Url, projectId);
            return VisualAssetOperationResult.Fail($"Image import failed: {ex.Message}");
        }
    }

    public async Task<VisualAssetOperationResult> UploadImageAsync(
        Guid userId,
        Guid projectId,
        UploadVideoImageCommand command,
        CancellationToken ct = default)
    {
        if (command.Length <= 0)
        {
            return VisualAssetOperationResult.Fail("Image file is empty.");
        }

        if (command.Length > MaxImportedImageBytes)
        {
            return VisualAssetOperationResult.Fail("Image exceeds the 20 MB upload limit.");
        }

        var mimeType = ResolveUploadImageMimeType(command.ContentType, command.FileName);
        if (mimeType is null)
        {
            return VisualAssetOperationResult.Fail($"Unsupported image type '{command.ContentType}'. Use PNG, JPEG, WebP, or GIF.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        var rawBytes = await ReadCappedBytesAsync(command.Content, MaxImportedImageBytes, ct);
        if (rawBytes is null)
        {
            return VisualAssetOperationResult.Fail("Image exceeds the 20 MB upload limit.");
        }

        if (rawBytes.Length == 0)
        {
            return VisualAssetOperationResult.Fail("Image file is empty.");
        }

        try
        {
            await using var ms = new MemoryStream(rawBytes);
            var targetProjectAspect = ResolveEffectiveAspectRatio(project, command.VersionId);
            var targetAspect = ResolveAspectRatio(null, targetProjectAspect);
            var transformed = await _imageEngine.ResizeImageAsync(ms, mimeType, maxDimension: 1920, ct);

            var fallbackTitle = Path.GetFileNameWithoutExtension(command.FileName);
            var assetTitle = string.IsNullOrWhiteSpace(command.Title)
                ? (string.IsNullOrWhiteSpace(fallbackTitle) ? "Uploaded Image" : TruncateTitle(fallbackTitle))
                : TruncateTitle(command.Title);

            var specJson = JsonSerializer.Serialize(new
            {
                Source = "upload",
                command.FileName,
                MimeType = mimeType
            });

            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.UploadedImage,
                assetTitle,
                transformed.Data,
                specJson,
                targetAspect,
                ct,
                transformed.Width,
                transformed.Height,
                targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed uploading image {FileName} for video project {ProjectId}.", command.FileName, projectId);
            return VisualAssetOperationResult.Fail($"Image upload failed: {ex.Message}");
        }
    }

    public async Task<VisualAssetOperationResult> RenderCodeBlockAsync(
        Guid userId,
        Guid projectId,
        RenderVideoCodeBlockRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return VisualAssetOperationResult.Fail("Code content cannot be empty.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        try
        {
            var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
            var isPortrait = targetProjectAspect == VideoAspectRatio.Portrait9x16;
            var options = new CodeRenderOptions(
                FontSize: isPortrait ? 24f : 26f,
                MinWidth: isPortrait ? 760 : 880,
                MaxWidth: isPortrait ? 1040 : 1680,
                Title: request.Title,
                ShowWindowControls: true);

            var block = new CodeBlock(request.Language?.Trim() ?? string.Empty, request.Code.TrimEnd('\r', '\n'));
            var theme = CodeTheme.FromString(request.Theme);
            var pngBytes = _codeRenderer.Render(block, theme, options);

            var languageLabel = string.IsNullOrWhiteSpace(block.Language) ? "Code" : block.Language.ToUpperInvariant();
            var assetTitle = string.IsNullOrWhiteSpace(request.Title)
                ? $"{languageLabel} snippet"
                : TruncateTitle(request.Title);

            var specJson = JsonSerializer.Serialize(request);
            var aspect = ResolveAspectRatio(null, targetProjectAspect);
            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.CodeBlock,
                assetTitle,
                pngBytes,
                specJson,
                aspect,
                ct,
                targetAspectRatio: targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed rendering code block asset for video project {ProjectId}.", projectId);
            return VisualAssetOperationResult.Fail($"Code block rendering failed: {ex.Message}");
        }
    }

    public async Task<VideoOperationResult<LinkMetadataPreviewDto>> PreviewLinkMetadataAsync(
        string url,
        CancellationToken ct = default)
    {
        if (!LinkPreviewMetadataFetcher.TryValidatePublicHttpUrl(url, out _, out var validationError))
        {
            return VideoOperationResult<LinkMetadataPreviewDto>.Fail(validationError ?? "Invalid URL.");
        }

        if (_linkPreviewFetcher is null)
        {
            return VideoOperationResult<LinkMetadataPreviewDto>.Fail("Link preview metadata fetcher is not configured.");
        }

        var fetch = await _linkPreviewFetcher.FetchAsync(url, includeImages: false, ct: ct);
        return VideoOperationResult<LinkMetadataPreviewDto>.Ok(new LinkMetadataPreviewDto(
            fetch.Metadata.Url,
            fetch.Metadata.Domain,
            fetch.Metadata.SiteName,
            fetch.Metadata.Title,
            fetch.Metadata.Description,
            fetch.Metadata.ImageUrl,
            fetch.Metadata.PublishedDate,
            fetch.IsSuccess,
            fetch.Warning));
    }

    public async Task<VisualAssetOperationResult> RenderLinkCardAsync(
        Guid userId,
        Guid projectId,
        RenderVideoLinkCardRequest request,
        CancellationToken ct = default)
    {
        if (!LinkPreviewMetadataFetcher.TryValidatePublicHttpUrl(request.Url, out var parsedUri, out var validationError))
        {
            return VisualAssetOperationResult.Fail(validationError ?? "URL must be a valid public http:// or https:// address.");
        }

        if (_linkPreviewFetcher is null)
        {
            return VisualAssetOperationResult.Fail("Link preview metadata fetcher is not configured.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VisualAssetOperationResult.NotFound("Video project not found.");
        }

        var normalizedLayout = string.Equals(request.Layout?.Trim(), "compact", StringComparison.OrdinalIgnoreCase)
            ? "compact"
            : "large";
        var normalizedTheme = string.Equals(request.Theme?.Trim(), "light", StringComparison.OrdinalIgnoreCase)
            ? "light"
            : "dark";

        var fetch = await _linkPreviewFetcher.FetchAsync(
            request.Url,
            includeImages: true,
            overrideImageUrl: request.ImageUrl,
            ct: ct);

        var headline = string.IsNullOrWhiteSpace(request.Headline)
            ? fetch.Metadata.Title
            : request.Headline.Trim();

        if (string.IsNullOrWhiteSpace(headline))
        {
            var reason = string.IsNullOrWhiteSpace(fetch.Warning)
                ? "Page did not expose an Open Graph title or <title>."
                : fetch.Warning;
            return VisualAssetOperationResult.Fail(
                $"Could not extract headline from URL ({reason}) Retry with an explicit 'headline' (and optional 'excerpt', 'siteName', 'imageUrl').");
        }

        var excerpt = string.IsNullOrWhiteSpace(request.Excerpt)
            ? fetch.Metadata.Description
            : request.Excerpt.Trim();
        var siteName = string.IsNullOrWhiteSpace(request.SiteName)
            ? fetch.Metadata.SiteName
            : request.SiteName.Trim();
        var publishedDate = string.IsNullOrWhiteSpace(request.PublishedDate)
            ? fetch.Metadata.PublishedDate
            : request.PublishedDate.Trim();
        var domain = !string.IsNullOrWhiteSpace(fetch.Metadata.Domain)
            ? fetch.Metadata.Domain
            : (parsedUri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? parsedUri.Host[4..] : parsedUri.Host);

        try
        {
            var renderReq = new LinkCardRenderRequest
            {
                Url = fetch.Metadata.Url,
                Domain = domain,
                SiteName = siteName,
                Headline = headline.Length > 240 ? headline[..240] : headline,
                Excerpt = excerpt is { Length: > 400 } ? excerpt[..400] : excerpt,
                HighlightQuote = string.IsNullOrWhiteSpace(request.HighlightQuote)
                    ? null
                    : (request.HighlightQuote.Trim().Length > 260 ? request.HighlightQuote.Trim()[..260] : request.HighlightQuote.Trim()),
                Badge = string.IsNullOrWhiteSpace(request.Badge)
                    ? null
                    : (request.Badge.Trim().Length > 32 ? request.Badge.Trim()[..32] : request.Badge.Trim()),
                PublishedDate = publishedDate,
                Layout = normalizedLayout,
                Theme = normalizedTheme,
                ThumbnailBase64 = fetch.Metadata.ThumbnailBase64,
                FaviconBase64 = fetch.Metadata.FaviconBase64
            };

            var pngBytes = await _imageEngine.RenderLinkCardAsync(renderReq, ct);
            var assetTitle = string.IsNullOrWhiteSpace(request.Title)
                ? TruncateTitle(headline)
                : TruncateTitle(request.Title);

            var specJson = JsonSerializer.Serialize(new
            {
                request.Url,
                Domain = domain,
                SiteName = siteName,
                Headline = renderReq.Headline,
                Excerpt = renderReq.Excerpt,
                renderReq.HighlightQuote,
                renderReq.Badge,
                PublishedDate = publishedDate,
                Layout = normalizedLayout,
                Theme = normalizedTheme,
                HasThumbnail = !string.IsNullOrEmpty(fetch.Metadata.ThumbnailBase64)
            });

            var targetProjectAspect = ResolveEffectiveAspectRatio(project, request.VersionId);
            var aspect = ResolveAspectRatio(null, targetProjectAspect);
            return await SaveVisualAssetAsync(
                project,
                VideoVisualAssetKind.LinkCard,
                assetTitle,
                pngBytes,
                specJson,
                aspect,
                ct,
                targetAspectRatio: targetProjectAspect);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed rendering link preview card for video project {ProjectId}.", projectId);
            return VisualAssetOperationResult.Fail($"Link card rendering failed: {ex.Message}");
        }
    }

    public Task<VideoOperationResult<VideoAssetInspectionResult>> InspectAssetAsync(
        Guid userId,
        Guid projectId,
        Guid assetId,
        int maxDimension = 512,
        CancellationToken ct = default)
        => InspectAssetAsync(userId, projectId, assetId, maxDimension, null, ct);

    public async Task<VideoOperationResult<VideoAssetInspectionResult>> InspectAssetAsync(
        Guid userId,
        Guid projectId,
        Guid assetId,
        int maxDimension,
        Guid? versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoAssetInspectionResult>.NotFound("Video project not found.");
        }

        var asset = project.VisualAssets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null)
        {
            return VideoOperationResult<VideoAssetInspectionResult>.NotFound($"Visual asset '{assetId:D}' not found.");
        }

        var isVideoAsset = asset.Kind == VideoVisualAssetKind.MotionGraphic
            || !asset.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        var inspectRelativePath = isVideoAsset ? asset.PosterFilePath : asset.FilePath;
        if (string.IsNullOrWhiteSpace(inspectRelativePath))
        {
            return VideoOperationResult<VideoAssetInspectionResult>.Fail("Visual asset has no preview poster image available for inspection.");
        }

        var fullPath = VideoStoragePathHelper.ResolveSafePath(_studioOptions.VideosRootPath, inspectRelativePath);
        if (!File.Exists(fullPath))
        {
            return VideoOperationResult<VideoAssetInspectionResult>.Fail("Visual asset file was not found on disk.");
        }

        await using var stream = File.OpenRead(fullPath);
        var clampedDim = Math.Clamp(maxDimension, 128, 1024);
        var resized = await _imageEngine.ResizeImageAsync(stream, "image/png", clampedDim, ct);
        var base64 = Convert.ToBase64String(resized.Data);
        var targetAspect = ResolveEffectiveAspectRatio(project, versionId);
        var displayHint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            asset.Width,
            asset.Height,
            asset.Kind,
            targetAspect);

        return VideoOperationResult<VideoAssetInspectionResult>.Ok(new VideoAssetInspectionResult(
            asset.Id,
            asset.Title,
            asset.Kind,
            asset.Width,
            asset.Height,
            resized.MimeType,
            base64,
            displayHint));
    }

    public async Task<VideoAssetDeleteResult> DeleteAssetAsync(
        Guid userId,
        Guid projectId,
        Guid assetId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoAssetDeleteResult.NotFound("Video project not found.");
        }

        var asset = project.VisualAssets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null)
        {
            return VideoAssetDeleteResult.NotFound($"Visual asset '{assetId:D}' not found.");
        }

        if (VideoClipEdlHelper.AnyVersionUsesAsset(project, assetId))
        {
            return VideoAssetDeleteResult.Fail(
                $"Asset '{assetId:D}' is currently referenced by an overlay in one or more project versions. Remove it with update_video_edl first.");
        }

        var filePath = VideoStoragePathHelper.ResolveSafePath(_studioOptions.VideosRootPath, asset.FilePath);
        var posterPath = !string.IsNullOrWhiteSpace(asset.PosterFilePath)
            ? VideoStoragePathHelper.ResolveSafePath(_studioOptions.VideosRootPath, asset.PosterFilePath)
            : null;
        _db.VideoVisualAssets.Remove(asset);
        await _db.SaveChangesAsync(ct);

        if (File.Exists(filePath))
        {
            try
            {
                File.Delete(filePath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed removing deleted visual asset file {FilePath}.", filePath);
            }
        }

        if (posterPath is not null && File.Exists(posterPath))
        {
            try
            {
                File.Delete(posterPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed removing deleted visual asset poster {PosterPath}.", posterPath);
            }
        }

        return VideoAssetDeleteResult.Ok();
    }

    private static async Task<byte[]?> ReadCappedBytesAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        return await ReadCappedBytesAsync(stream, maxBytes, ct);
    }

    private static async Task<byte[]?> ReadCappedBytesAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        await using var ms = new MemoryStream();
        var buffer = new byte[16384];
        var total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer, ct);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > maxBytes)
            {
                return null;
            }

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private static string? ResolveUploadImageMimeType(string? contentType, string? fileName)
    {
        var normalized = contentType?.Trim().Split(';', 2)[0].Trim();
        if (!string.IsNullOrWhiteSpace(normalized)
            && !string.Equals(normalized, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(normalized, "image/svg+xml", StringComparison.OrdinalIgnoreCase)
                || !normalized.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return normalized;
        }

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => null
        };
    }

    private static string DeriveTitleFromUri(Uri uri)
    {
        var name = Path.GetFileNameWithoutExtension(uri.LocalPath);
        return string.IsNullOrWhiteSpace(name) ? "Imported Image" : TruncateTitle(name);
    }

    private async Task<VisualAssetOperationResult> SaveVisualAssetAsync(
        VideoProject project,
        VideoVisualAssetKind kind,
        string title,
        byte[] imageBytes,
        string specJson,
        string aspectRatio,
        CancellationToken ct,
        int knownWidth = 0,
        int knownHeight = 0,
        VideoAspectRatio? targetAspectRatio = null)
    {
        var (width, height) = knownWidth > 0 && knownHeight > 0
            ? (knownWidth, knownHeight)
            : ReadPngDimensions(imageBytes, aspectRatio);

        var assetId = Guid.NewGuid();
        var relativePath = $"projects/{project.Id:D}/assets/{assetId:D}.png";
        var fullPath = VideoStoragePathHelper.ResolveSafePath(_studioOptions.VideosRootPath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, imageBytes, ct);

        var entity = VideoVisualAsset.Create(
            project.Id,
            kind,
            title,
            relativePath,
            width,
            height,
            specJson);

        _db.VideoVisualAssets.Add(entity);
        await _db.SaveChangesAsync(ct);

        var dto = new VideoVisualAssetDto(entity, _signedUrlService);
        return VisualAssetOperationResult.Ok(dto, relativePath, targetAspectRatio ?? project.AspectRatio);
    }

    private static VideoAspectRatio ResolveEffectiveAspectRatio(VideoProject project, Guid? versionId)
    {
        if (versionId.HasValue)
        {
            var ver = project.Versions.FirstOrDefault(v => v.Id == versionId.Value);
            if (ver is not null)
            {
                return ver.AspectRatio;
            }
        }

        var primary = project.Versions.FirstOrDefault(v => v.IsPrimary);
        return primary?.AspectRatio ?? project.AspectRatio;
    }

    private async Task<SharedTemplateRecord?> ResolveUserTemplateAsync(
        Guid userId,
        string templateIdOrName,
        CancellationToken ct)
    {
        var trimmed = templateIdOrName.Trim();
        if (Guid.TryParse(trimmed, out var templateGuid))
        {
            var byId = await _db.Templates
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == templateGuid && t.UserId == userId, ct);
            if (byId is not null)
            {
                return byId;
            }
        }

        var lowerName = trimmed.ToLower();
        return await _db.Templates
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Name.ToLower() == lowerName && t.UserId == userId, ct);
    }

    private async Task ResolveStaticTemplateImagesAsync(
        VideoProject project,
        string schemaJson,
        IDictionary<string, (Stream Stream, string FileName, string MimeType)> images,
        IList<IDisposable> streamsToDispose,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(schemaJson))
        {
            return;
        }

        try
        {
            var doc = JsonNode.Parse(schemaJson);
            var layers = doc?["layers"]?.AsArray();
            if (layers is null)
            {
                return;
            }

            foreach (var layer in layers)
            {
                if (layer is null)
                {
                    continue;
                }

                var type = layer["type"]?.GetValue<string>();
                if (!string.Equals(type, "image", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var src = layer["src"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(src) || images.ContainsKey(src))
                {
                    continue;
                }

                var mediaId = ExtractAssetOrMediaId(src, out _);
                if (mediaId.HasValue && mediaId.Value != Guid.Empty)
                {
                    await TryAttachAssetOrMediaAsync(
                        project,
                        mediaId.Value,
                        src,
                        images,
                        streamsToDispose,
                        ct);
                }
            }
        }
        catch (JsonException)
        {
        }
    }

    private async Task<bool> TryAttachAssetOrMediaAsync(
        VideoProject project,
        Guid id,
        string imageKey,
        IDictionary<string, (Stream Stream, string FileName, string MimeType)> images,
        IList<IDisposable> streamsToDispose,
        CancellationToken ct)
    {
        if (images.ContainsKey(imageKey))
        {
            return true;
        }

        var videoAsset = project.VisualAssets.FirstOrDefault(a => a.Id == id);
        if (videoAsset is not null)
        {
            var fullPath = VideoStoragePathHelper.ResolveSafePath(_studioOptions.VideosRootPath, videoAsset.FilePath);
            if (File.Exists(fullPath))
            {
                var stream = File.OpenRead(fullPath);
                streamsToDispose.Add(stream);
                images[imageKey] = (stream, Path.GetFileName(fullPath), "image/png");
                return true;
            }
        }

        try
        {
            var media = await _db.MediaAssets
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == id, ct);

            if (media is not null && !string.IsNullOrWhiteSpace(media.FilePath))
            {
                var fullPath = VideoStoragePathHelper.ResolveSafePath(_studioOptions.UploadsRootPath, media.FilePath);
                if (File.Exists(fullPath))
                {
                    var stream = File.OpenRead(fullPath);
                    streamsToDispose.Add(stream);
                    images[imageKey] = (stream, Path.GetFileName(fullPath), media.MimeType);
                    return true;
                }
            }
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "Unable to query shared MediaAssets table for media {MediaId}.", id);
        }

        return false;
    }

    private static IReadOnlyList<VideoTemplateSlotDto> ParseTemplateSlots(string schemaJson)
    {
        var slots = new List<VideoTemplateSlotDto>();
        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            if (doc.RootElement.TryGetProperty("slots", out var slotsEl) && slotsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var slotEl in slotsEl.EnumerateArray())
                {
                    var name = slotEl.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    var type = slotEl.TryGetProperty("type", out var t) ? t.GetString() ?? "text" : "text";
                    var required = slotEl.TryGetProperty("required", out var r) && r.GetBoolean();
                    var description = slotEl.TryGetProperty("description", out var d) ? d.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        slots.Add(new VideoTemplateSlotDto(name, type, required, description));
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return slots;
    }

    private static Dictionary<string, string> NormalizeInputSlots(
        Dictionary<string, string> inputSlots,
        string schemaJson)
    {
        var normalized = new Dictionary<string, string>(inputSlots, StringComparer.OrdinalIgnoreCase);

        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            if (!doc.RootElement.TryGetProperty("slots", out var slotsEl) || slotsEl.ValueKind != JsonValueKind.Array)
            {
                return normalized;
            }

            foreach (var s in slotsEl.EnumerateArray())
            {
                if (!s.TryGetProperty("name", out var n) || n.GetString() is not { } canonical || string.IsNullOrWhiteSpace(canonical))
                {
                    continue;
                }

                if (normalized.ContainsKey(canonical))
                {
                    continue;
                }

                var cleanCanonical = canonical.Replace("_", string.Empty).Replace("-", string.Empty);
                var foundKey = normalized.Keys.FirstOrDefault(k =>
                    k.Replace("_", string.Empty).Replace("-", string.Empty).Equals(cleanCanonical, StringComparison.OrdinalIgnoreCase));

                foundKey ??= FindSlotAliasKey(canonical, normalized.Keys);

                if (foundKey is not null && normalized.TryGetValue(foundKey, out var val))
                {
                    normalized[canonical] = val;
                }
            }
        }
        catch (JsonException)
        {
        }

        return normalized;
    }

    private static string? FindSlotAliasKey(string canonical, IEnumerable<string> keys)
    {
        var keyList = keys as ICollection<string> ?? keys.ToList();
        if (canonical.Equals("quote_text", StringComparison.OrdinalIgnoreCase) || canonical.Equals("quote", StringComparison.OrdinalIgnoreCase))
        {
            return keyList.FirstOrDefault(k =>
                k.Equals("quote", StringComparison.OrdinalIgnoreCase)
                || k.Equals("quote_text", StringComparison.OrdinalIgnoreCase)
                || k.Equals("text", StringComparison.OrdinalIgnoreCase));
        }

        if (canonical.Equals("background_image", StringComparison.OrdinalIgnoreCase) || canonical.Equals("bg", StringComparison.OrdinalIgnoreCase))
        {
            return keyList.FirstOrDefault(k =>
                k.Equals("image", StringComparison.OrdinalIgnoreCase)
                || k.Equals("background_image", StringComparison.OrdinalIgnoreCase)
                || k.Equals("bg", StringComparison.OrdinalIgnoreCase)
                || k.Equals("background", StringComparison.OrdinalIgnoreCase));
        }

        if (canonical.Equals("headline", StringComparison.OrdinalIgnoreCase) || canonical.Equals("slide_title", StringComparison.OrdinalIgnoreCase))
        {
            return keyList.FirstOrDefault(k =>
                k.Equals("title", StringComparison.OrdinalIgnoreCase)
                || k.Equals("headline", StringComparison.OrdinalIgnoreCase)
                || k.Equals("header", StringComparison.OrdinalIgnoreCase));
        }

        if (canonical.Equals("body_text", StringComparison.OrdinalIgnoreCase) || canonical.Equals("slide_body", StringComparison.OrdinalIgnoreCase))
        {
            return keyList.FirstOrDefault(k =>
                k.Equals("body", StringComparison.OrdinalIgnoreCase)
                || k.Equals("body_text", StringComparison.OrdinalIgnoreCase)
                || k.Equals("content", StringComparison.OrdinalIgnoreCase)
                || k.Equals("description", StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static Guid? ExtractAssetOrMediaId(string reference, out bool hasExplicitScheme)
    {
        hasExplicitScheme = false;
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var trimmed = reference.Trim();
        string[] prefixes = ["asset://", "media://", "file://", "/api/media/"];
        foreach (var prefix in prefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                hasExplicitScheme = true;
                var idPart = trimmed[prefix.Length..].TrimEnd('/');
                return Guid.TryParse(idPart, out var parsed) ? parsed : null;
            }
        }

        return Guid.TryParse(trimmed, out var directId) ? directId : null;
    }

    private static string ResolveAspectRatio(string? requested, VideoAspectRatio projectAspect)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested.Trim();
        }

        return projectAspect == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9";
    }

    private static (int Width, int Height) ReadPngDimensions(byte[] bytes, string aspectRatio)
    {
        if (bytes.Length >= 24
            && bytes[0] == 0x89
            && bytes[1] == 0x50
            && bytes[2] == 0x4E
            && bytes[3] == 0x47)
        {
            var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
            var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
            if (width > 0 && height > 0)
            {
                return (width, height);
            }
        }

        return string.Equals(aspectRatio, "9:16", StringComparison.Ordinal)
            ? (1080, 1920)
            : (1920, 1080);
    }

    private static string TruncateTitle(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length > 80 ? trimmed[..77] + "..." : trimmed;
    }
}
