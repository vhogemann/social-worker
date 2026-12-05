using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.Api.Features.Charts.Models;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.Api.Features.Media;

namespace SocialWorker.Api.Features.Charts.Services;

public sealed class ChartService
{
    private static readonly Regex SlugRegex = new(@"[^a-z0-9\-]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private readonly IImageEngineClient _imageEngineClient;
    private readonly MediaService _mediaService;
    private readonly ILogger<ChartService> _logger;
    private readonly IChartDatasourceOrchestrator? _datasourceOrchestrator;

    public ChartService(
        IImageEngineClient imageEngineClient,
        MediaService mediaService,
        ILogger<ChartService> logger,
        IChartDatasourceOrchestrator? datasourceOrchestrator = null)
    {
        _imageEngineClient = imageEngineClient;
        _mediaService = mediaService;
        _logger = logger;
        _datasourceOrchestrator = datasourceOrchestrator;
    }

    public async Task<ChartResult> RenderAndAttachChartAsync(
        Guid userId,
        Guid draftId,
        ChartRenderRequest request,
        CancellationToken ct = default)
    {
        var effectiveRequest = request;

        if (request.Datasource != null)
        {
            if (_datasourceOrchestrator == null)
            {
                return new ChartResult(false, null, null, "Chart datasources are not configured.", "Chart datasources are not configured.");
            }

            var resolved = await _datasourceOrchestrator.ResolveAsync(request.Datasource, ct);
            if (!resolved.Success || resolved.Data == null)
            {
                var err = resolved.Error ?? "Failed to resolve chart datasource.";
                return new ChartResult(false, null, null, err, err);
            }

            var data = resolved.Data;
            effectiveRequest = request with
            {
                Type = !string.IsNullOrWhiteSpace(request.Type) ? request.Type : data.DefaultChartType,
                Labels = data.Labels,
                Datasets = data.Datasets,
                Title = !string.IsNullOrWhiteSpace(request.Title) ? request.Title : data.DefaultTitle,
                Subtitle = !string.IsNullOrWhiteSpace(request.Subtitle) ? request.Subtitle : data.DefaultSubtitle,
                Datasource = null,
            };
        }

        if (string.IsNullOrWhiteSpace(effectiveRequest.Type))
        {
            return new ChartResult(false, null, null, "Chart type is required.", "Chart type is required.");
        }

        if (effectiveRequest.Labels == null || effectiveRequest.Labels.Count == 0)
        {
            return new ChartResult(false, null, null, "Chart labels cannot be empty.", "Labels cannot be empty.");
        }

        if (effectiveRequest.Datasets == null || effectiveRequest.Datasets.Count == 0)
        {
            return new ChartResult(false, null, null, "Chart datasets cannot be empty.", "Datasets cannot be empty.");
        }

        try
        {
            var pngBytes = await _imageEngineClient.RenderChartAsync(effectiveRequest, ct);

            var titleOrType = string.IsNullOrWhiteSpace(effectiveRequest.Title)
                ? effectiveRequest.Type.ToLowerInvariant()
                : effectiveRequest.Title.Trim();

            var slug = SlugRegex.Replace(titleOrType.ToLowerInvariant().Replace(' ', '-'), "");
            if (string.IsNullOrWhiteSpace(slug))
            {
                slug = effectiveRequest.Type.ToLowerInvariant();
            }

            var fileName = $"chart-{slug}-{Guid.NewGuid().ToString("N")[..8]}.png";
            var linkText = string.IsNullOrWhiteSpace(effectiveRequest.Title)
                ? $"{effectiveRequest.Type} chart"
                : effectiveRequest.Title.Trim();

            var altText = string.IsNullOrWhiteSpace(effectiveRequest.Subtitle)
                ? $"Chart: {linkText}"
                : $"Chart: {linkText} - {effectiveRequest.Subtitle.Trim()}";

            using var stream = new MemoryStream(pngBytes);
            var cmd = new UploadMediaCommand(
                userId,
                draftId,
                fileName,
                "image/png",
                stream,
                AltText: altText,
                MarkdownLinkText: linkText);

            var uploadResult = await _mediaService.UploadMediaAsync(cmd, ct);
            var tag = $"![{linkText}](media://{uploadResult.Id})";
            var message = $"Successfully rendered {effectiveRequest.Type} chart and attached to draft: {tag}";

            return new ChartResult(true, uploadResult.Id, tag, message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to render and store chart for draft {DraftId}", draftId);
            return new ChartResult(false, null, null, $"Failed to render chart: {ex.Message}", ex.Message);
        }
    }
}
