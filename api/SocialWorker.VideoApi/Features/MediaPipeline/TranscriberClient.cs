using System.Net.Http.Json;

namespace SocialWorker.VideoApi.Features.MediaPipeline;

public interface ITranscriberClient
{
    Task<TranscriberFileResponse> TranscribeFileAsync(TranscriberFileRequest request, CancellationToken ct = default);
}

public sealed class TranscriberClient : ITranscriberClient
{
    private readonly HttpClient _httpClient;

    public TranscriberClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<TranscriberFileResponse> TranscribeFileAsync(TranscriberFileRequest request, CancellationToken ct = default)
    {
        using var response = await _httpClient.PostAsJsonAsync("/transcribe-file", request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TranscriberFileResponse>(ct)
            ?? throw new InvalidOperationException("transcriber returned empty /transcribe-file response.");
    }
}
