using System.Net.Http.Json;

namespace SocialWorker.VideoApi.Features.MediaPipeline;

public interface IVideoEngineClient
{
    Task<VideoEngineProbeResponse> ProbeAsync(VideoEngineProbeRequest request, CancellationToken ct = default);
    Task<VideoEngineAnalyzeResponse> AnalyzeAsync(VideoEngineAnalyzeRequest request, CancellationToken ct = default);
    Task<VideoEngineRenderStartResponse> StartRenderAsync(VideoEngineRenderRequest request, CancellationToken ct = default);
    Task<VideoEngineRenderStatusResponse> GetRenderStatusAsync(string jobId, CancellationToken ct = default);
}

public sealed class VideoEngineClient : IVideoEngineClient
{
    private readonly HttpClient _httpClient;

    public VideoEngineClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<VideoEngineProbeResponse> ProbeAsync(VideoEngineProbeRequest request, CancellationToken ct = default)
    {
        using var response = await _httpClient.PostAsJsonAsync("/probe", request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<VideoEngineProbeResponse>(ct)
            ?? throw new InvalidOperationException("video-engine returned empty /probe response.");
    }

    public async Task<VideoEngineAnalyzeResponse> AnalyzeAsync(VideoEngineAnalyzeRequest request, CancellationToken ct = default)
    {
        using var response = await _httpClient.PostAsJsonAsync("/analyze", request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<VideoEngineAnalyzeResponse>(ct)
            ?? throw new InvalidOperationException("video-engine returned empty /analyze response.");
    }

    public async Task<VideoEngineRenderStartResponse> StartRenderAsync(VideoEngineRenderRequest request, CancellationToken ct = default)
    {
        using var response = await _httpClient.PostAsJsonAsync("/render", request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<VideoEngineRenderStartResponse>(ct)
            ?? throw new InvalidOperationException("video-engine returned empty /render response.");
    }

    public async Task<VideoEngineRenderStatusResponse> GetRenderStatusAsync(string jobId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        using var response = await _httpClient.GetAsync($"/render/{Uri.EscapeDataString(jobId)}", ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<VideoEngineRenderStatusResponse>(ct)
            ?? throw new InvalidOperationException("video-engine returned empty /render/{jobId} response.");
    }
}
