using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.LinkPreviews.Models;

namespace SocialWorker.VisualClients.ImageEngine;

public interface IImageEngineClient
{
    Task<ImageTransformResult> ResizeImageAsync(
        Stream stream,
        string mimeType,
        int maxDimension = 1200,
        CancellationToken ct = default);

    Task<ImageTransformResult> FormatAspectRatioAsync(
        Stream stream,
        string mimeType,
        string targetRatio = "1:1",
        string fitMode = "blur_padding",
        CancellationToken ct = default);

    Task<byte[]> RenderTemplateAsync(
        string templateJson,
        IDictionary<string, string>? slots = null,
        IDictionary<string, (Stream Stream, string FileName, string MimeType)>? images = null,
        CancellationToken ct = default);

    Task<byte[]> RenderChartAsync(
        ChartRenderRequest request,
        CancellationToken ct = default);

    Task<byte[]> RenderDiagramAsync(
        DiagramRenderRequest request,
        CancellationToken ct = default);

    Task<byte[]> RenderLinkCardAsync(
        LinkCardRenderRequest request,
        CancellationToken ct = default);

    Task<bool> HealthCheckAsync(CancellationToken ct = default);
}
