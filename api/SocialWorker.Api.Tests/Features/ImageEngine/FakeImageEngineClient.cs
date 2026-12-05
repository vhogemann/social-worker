using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Models;

namespace SocialWorker.Api.Tests.Features.ImageEngine;

public sealed class FakeImageEngineClient : IImageEngineClient
{
    public byte[] DummyBytes { get; set; } = new byte[] { 1, 2, 3, 4 };
    public int ResizedWidth { get; set; } = 100;
    public int ResizedHeight { get; set; } = 100;

    public async Task<ImageTransformResult> ResizeImageAsync(
        Stream stream,
        string mimeType,
        int maxDimension = 1200,
        CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        return new ImageTransformResult(bytes.Length > 0 ? bytes : DummyBytes, ResizedWidth, ResizedHeight, mimeType);
    }

    public async Task<ImageTransformResult> FormatAspectRatioAsync(
        Stream stream,
        string mimeType,
        string targetRatio = "1:1",
        string fitMode = "blur_padding",
        CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        return new ImageTransformResult(bytes.Length > 0 ? bytes : DummyBytes, 1080, 1080, mimeType);
    }

    public Task<byte[]> RenderTemplateAsync(
        string templateJson,
        IDictionary<string, string>? slots = null,
        IDictionary<string, (Stream Stream, string FileName, string MimeType)>? images = null,
        CancellationToken ct = default)
    {
        return Task.FromResult(DummyBytes);
    }

    public Func<ChartRenderRequest, Task<byte[]>>? RenderChartHandler { get; set; }

    public Task<byte[]> RenderChartAsync(
        ChartRenderRequest request,
        CancellationToken ct = default)
    {
        if (RenderChartHandler != null)
        {
            return RenderChartHandler(request);
        }
        return Task.FromResult(DummyBytes);
    }

    public Func<DiagramRenderRequest, Task<byte[]>>? RenderDiagramHandler { get; set; }

    public Task<byte[]> RenderDiagramAsync(
        DiagramRenderRequest request,
        CancellationToken ct = default)
    {
        if (RenderDiagramHandler != null)
        {
            return RenderDiagramHandler(request);
        }
        return Task.FromResult(DummyBytes);
    }

    public Task<byte[]> RenderLinkCardAsync(
        LinkCardRenderRequest request,
        CancellationToken ct = default)
    {
        return Task.FromResult(DummyBytes);
    }

    public Task<bool> HealthCheckAsync(CancellationToken ct = default)
    {
        return Task.FromResult(true);
    }
}
