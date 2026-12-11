using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using SocialWorker.Api.Features.Workflows.Models;

namespace SocialWorker.Api.Features.Workflows.Services;

public interface IVideoStudioClient
{
    Task<IReadOnlyList<VideoStudioRenderedProjectDto>> ListRenderedProjectsAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<VideoStudioPackageDto?> GetProjectPackageAsync(
        Guid projectId,
        CancellationToken ct = default);

    Task<VideoStudioPackageDto?> GetProjectPackageAsync(
        Guid projectId,
        Guid? versionId,
        CancellationToken ct = default)
        => GetProjectPackageAsync(projectId, ct);
}

public sealed class VideoStudioClient : IVideoStudioClient
{
    private const string InternalKeyHeader = "X-VideoStudio-Internal-Key";

    private readonly HttpClient _httpClient;
    private readonly VideoStudioClientOptions _options;

    public VideoStudioClient(
        HttpClient httpClient,
        IOptions<VideoStudioClientOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<IReadOnlyList<VideoStudioRenderedProjectDto>> ListRenderedProjectsAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        using var req = CreateRequest(HttpMethod.Get, $"/api/videos/internal/projects/rendered?userId={userId:D}");
        using var resp = await _httpClient.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        return await resp.Content.ReadFromJsonAsync<List<VideoStudioRenderedProjectDto>>(cancellationToken: ct)
            ?? [];
    }

    public Task<VideoStudioPackageDto?> GetProjectPackageAsync(
        Guid projectId,
        CancellationToken ct = default)
        => GetProjectPackageAsync(projectId, null, ct);

    public async Task<VideoStudioPackageDto?> GetProjectPackageAsync(
        Guid projectId,
        Guid? versionId,
        CancellationToken ct = default)
    {
        var uri = versionId.HasValue
            ? $"/api/videos/internal/projects/{projectId:D}/package?versionId={versionId.Value:D}"
            : $"/api/videos/internal/projects/{projectId:D}/package";
        using var req = CreateRequest(HttpMethod.Get, uri);
        using var resp = await _httpClient.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<VideoStudioPackageDto>(cancellationToken: ct);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativeUri)
    {
        var req = new HttpRequestMessage(method, relativeUri);
        if (!string.IsNullOrWhiteSpace(_options.InternalServiceKey))
        {
            req.Headers.TryAddWithoutValidation(InternalKeyHeader, _options.InternalServiceKey);
        }

        return req;
    }
}
