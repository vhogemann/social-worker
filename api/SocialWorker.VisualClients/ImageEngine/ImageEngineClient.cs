using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.LinkPreviews.Models;

namespace SocialWorker.VisualClients.ImageEngine;

public sealed class ImageEngineClient : IImageEngineClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ImageEngineClient> _logger;

    public ImageEngineClient(HttpClient httpClient, ILogger<ImageEngineClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<ImageTransformResult> ResizeImageAsync(
        Stream stream,
        string mimeType,
        int maxDimension = 1200,
        CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();

        var streamContent = new StreamContent(stream);
        streamContent.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(mimeType) ? "image/jpeg" : mimeType);
        content.Add(streamContent, "file", "image.bin");
        content.Add(new StringContent(maxDimension.ToString()), "max_dimension");

        var response = await _httpClient.PostAsync("/transform/resize", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("ImageEngine resize failed with status {Status}: {Error}", response.StatusCode, err);
            throw new InvalidOperationException($"Image resize failed: {response.StatusCode} - {err}");
        }

        var data = await response.Content.ReadAsByteArrayAsync(ct);
        var resMime = response.Content.Headers.ContentType?.MediaType ?? mimeType;

        var width = TryGetHeaderInt(response, "X-Width", maxDimension);
        var height = TryGetHeaderInt(response, "X-Height", maxDimension);

        return new ImageTransformResult(data, width, height, resMime);
    }

    public async Task<ImageTransformResult> FormatAspectRatioAsync(
        Stream stream,
        string mimeType,
        string targetRatio = "1:1",
        string fitMode = "blur_padding",
        CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();

        var streamContent = new StreamContent(stream);
        streamContent.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(mimeType) ? "image/jpeg" : mimeType);
        content.Add(streamContent, "file", "image.bin");
        content.Add(new StringContent(targetRatio), "target_ratio");
        content.Add(new StringContent(fitMode), "fit_mode");

        var response = await _httpClient.PostAsync("/transform/aspect-ratio", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("ImageEngine aspect-ratio transform failed with status {Status}: {Error}", response.StatusCode, err);
            throw new InvalidOperationException($"Aspect-ratio transform failed: {response.StatusCode} - {err}");
        }

        var data = await response.Content.ReadAsByteArrayAsync(ct);
        var resMime = response.Content.Headers.ContentType?.MediaType ?? "image/jpeg";

        var width = TryGetHeaderInt(response, "X-Width", 1080);
        var height = TryGetHeaderInt(response, "X-Height", 1080);

        return new ImageTransformResult(data, width, height, resMime);
    }

    public async Task<byte[]> RenderTemplateAsync(
        string templateJson,
        IDictionary<string, string>? slots = null,
        IDictionary<string, (Stream Stream, string FileName, string MimeType)>? images = null,
        CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();

        content.Add(new StringContent(templateJson), "template");

        if (slots != null && slots.Count > 0)
        {
            var slotsJson = JsonSerializer.Serialize(slots);
            content.Add(new StringContent(slotsJson), "slots");
        }

        if (images != null)
        {
            foreach (var kvp in images)
            {
                var (imgStream, fileName, mime) = kvp.Value;
                byte[] bytes;
                if (imgStream is MemoryStream ms)
                {
                    bytes = ms.ToArray();
                }
                else
                {
                    using var tempMs = new MemoryStream();
                    if (imgStream.CanSeek)
                    {
                        imgStream.Position = 0;
                    }
                    await imgStream.CopyToAsync(tempMs, ct);
                    bytes = tempMs.ToArray();
                }

                var byteContent = new ByteArrayContent(bytes);
                byteContent.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(mime) ? "image/png" : mime);
                content.Add(byteContent, kvp.Key, string.IsNullOrWhiteSpace(fileName) ? $"{kvp.Key}.png" : fileName);
            }
        }

        var response = await _httpClient.PostAsync("/render/template", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("ImageEngine template render failed with status {Status}: {Error}", response.StatusCode, err);
            throw new InvalidOperationException($"Template render failed: {response.StatusCode} - {err}");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]> RenderChartAsync(ChartRenderRequest request, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(request);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("/render/chart", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("ImageEngine chart render failed with status {Status}: {Error}", response.StatusCode, err);
            throw new InvalidOperationException($"Chart render failed: {response.StatusCode} - {err}");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]> RenderDiagramAsync(DiagramRenderRequest request, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(request);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("/render/diagram", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                var syntaxMessage = ExtractDiagramSyntaxError(err);
                throw new ArgumentException(syntaxMessage);
            }

            _logger.LogError("ImageEngine diagram render failed with status {Status}: {Error}", response.StatusCode, err);
            throw new InvalidOperationException($"Diagram render failed: {response.StatusCode} - {err}");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]> RenderLinkCardAsync(
        LinkCardRenderRequest request,
        CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(request);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("/render/link-card", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("ImageEngine link card render failed with status {Status}: {Error}", response.StatusCode, err);
            throw new InvalidOperationException($"Link card render failed: {response.StatusCode} - {err}");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private static string ExtractDiagramSyntaxError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var error = root.TryGetProperty("error", out var errProp) ? errProp.GetString() : null;
            var hint = root.TryGetProperty("hint", out var hintProp) ? hintProp.GetString() : null;
            if (!string.IsNullOrWhiteSpace(error) && !string.IsNullOrWhiteSpace(hint))
            {
                return $"{error} {hint}";
            }
            if (!string.IsNullOrWhiteSpace(error))
            {
                return error;
            }
        }
        catch (JsonException)
        {
        }

        return $"Invalid diagram request: {body}";
    }

    public async Task<bool> HealthCheckAsync(CancellationToken ct = default)
    {
        try
        {
            var response = await _httpClient.GetAsync("/health", ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ImageEngine health check failed");
            return false;
        }
    }

    private static int TryGetHeaderInt(HttpResponseMessage response, string headerName, int fallback)
    {
        if (response.Headers.TryGetValues(headerName, out var values))
        {
            var str = values.FirstOrDefault();
            if (int.TryParse(str, out var parsed))
            {
                return parsed;
            }
        }
        return fallback;
    }
}
