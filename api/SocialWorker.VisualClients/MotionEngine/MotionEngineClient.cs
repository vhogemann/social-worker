using System.Net.Http.Json;
using System.Text.Json;

namespace SocialWorker.VisualClients.MotionEngine;

public sealed class MotionEngineClient : IMotionEngineClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;

    public MotionEngineClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<MotionPresetDescriptor>> ListPresetsAsync(CancellationToken ct = default)
    {
        using var response = await _httpClient.GetAsync("/presets", ct);
        response.EnsureSuccessStatusCode();
        var items = await response.Content.ReadFromJsonAsync<List<MotionPresetDescriptor>>(JsonOptions, ct);
        return items ?? [];
    }

    public async Task<MotionRenderResult> RenderPresetAsync(RenderMotionPresetRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var response = await _httpClient.PostAsJsonAsync("/render/preset", request, JsonOptions, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Motion engine render failed ({(int)response.StatusCode}): {body}");
        }

        var result = await response.Content.ReadFromJsonAsync<MotionRenderResult>(JsonOptions, ct);
        return result ?? throw new InvalidOperationException("Motion engine returned an empty render response.");
    }
}
