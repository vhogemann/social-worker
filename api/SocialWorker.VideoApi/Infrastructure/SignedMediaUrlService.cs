using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace SocialWorker.VideoApi.Infrastructure;

public interface ISignedMediaUrlService
{
    string BuildSignedProxyUrl(Guid projectId);
    string BuildSignedClipProxyUrl(Guid projectId, Guid clipId);
    string BuildSignedOutputUrl(Guid projectId);
    string BuildSignedVersionOutputUrl(Guid projectId, Guid versionId);
    string BuildSignedAssetUrl(Guid projectId, Guid assetId);
    string BuildSignedAssetPosterUrl(Guid projectId, Guid assetId);
    string BuildSignedSubtitlesUrl(Guid projectId);
    string BuildSignedVersionSubtitlesUrl(Guid projectId, Guid versionId);
    bool ValidateSignature(Guid projectId, string resourceKind, string? resourceId, long expiresUnix, string? signature);
}

public sealed class SignedMediaUrlService : ISignedMediaUrlService
{
    private readonly byte[] _hmacKey;
    private readonly VideoStudioOptions _options;
    private readonly TimeProvider _timeProvider;

    public SignedMediaUrlService(
        IConfiguration configuration,
        IOptions<VideoStudioOptions> options,
        TimeProvider? timeProvider = null)
    {
        var secret = configuration["Auth:JwtSecret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            secret = "social_worker_super_secret_jwt_key_that_is_long_enough_for_security";
        }

        _hmacKey = Encoding.UTF8.GetBytes($"video-studio-media:{secret}");
        _options = options.Value;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string BuildSignedProxyUrl(Guid projectId)
    {
        return BuildSignedUrl(projectId, "proxy", null, $"/api/videos/{projectId}/proxy");
    }

    public string BuildSignedClipProxyUrl(Guid projectId, Guid clipId)
    {
        var cid = clipId.ToString("D");
        return BuildSignedUrl(projectId, "clip-proxy", cid, $"/api/videos/{projectId}/clips/{cid}/proxy");
    }

    public string BuildSignedOutputUrl(Guid projectId)
    {
        return BuildSignedUrl(projectId, "output", null, $"/api/videos/{projectId}/output");
    }

    public string BuildSignedVersionOutputUrl(Guid projectId, Guid versionId)
    {
        var vid = versionId.ToString("D");
        return BuildSignedUrl(projectId, "version-output", vid, $"/api/videos/{projectId}/versions/{vid}/output");
    }

    public string BuildSignedAssetUrl(Guid projectId, Guid assetId)
    {
        var id = assetId.ToString("D");
        return BuildSignedUrl(projectId, "asset", id, $"/api/videos/{projectId}/assets/{id}");
    }

    public string BuildSignedAssetPosterUrl(Guid projectId, Guid assetId)
    {
        var id = assetId.ToString("D");
        return BuildSignedUrl(projectId, "asset-poster", id, $"/api/videos/{projectId}/assets/{id}/poster");
    }

    public string BuildSignedSubtitlesUrl(Guid projectId)
    {
        return BuildSignedUrl(projectId, "subtitles", null, $"/api/videos/{projectId}/subtitles.srt");
    }

    public string BuildSignedVersionSubtitlesUrl(Guid projectId, Guid versionId)
    {
        var vid = versionId.ToString("D");
        return BuildSignedUrl(projectId, "version-subtitles", vid, $"/api/videos/{projectId}/versions/{vid}/subtitles.srt");
    }

    public bool ValidateSignature(
        Guid projectId,
        string resourceKind,
        string? resourceId,
        long expiresUnix,
        string? signature)
    {
        if (projectId == Guid.Empty || string.IsNullOrWhiteSpace(resourceKind) || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var nowUnix = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
        if (expiresUnix < nowUnix)
        {
            return false;
        }

        var expected = ComputeSignature(projectId, resourceKind, resourceId ?? string.Empty, expiresUnix);
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var actualBytes = Encoding.ASCII.GetBytes(signature.Trim());

        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private string BuildSignedUrl(Guid projectId, string resourceKind, string? resourceId, string basePath)
    {
        var ttl = Math.Max(60, _options.SignedUrlTtlSeconds);
        var expiresUnix = _timeProvider.GetUtcNow().AddSeconds(ttl).ToUnixTimeSeconds();
        var sig = ComputeSignature(projectId, resourceKind, resourceId ?? string.Empty, expiresUnix);
        return $"{basePath}?expires={expiresUnix}&sig={Uri.EscapeDataString(sig)}";
    }

    private string ComputeSignature(Guid projectId, string resourceKind, string resourceId, long expiresUnix)
    {
        var payload = $"{projectId:D}:{resourceKind}:{resourceId}:{expiresUnix}";
        using var hmac = new HMACSHA256(_hmacKey);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
