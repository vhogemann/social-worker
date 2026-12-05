using System.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class SignedMediaUrlServiceTests
{
    [Fact]
    public void BuildAndValidateSignature_AcceptsValidUrl_AndRejectsTampering()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var options = Options.Create(new VideoStudioOptions { SignedUrlTtlSeconds = 300 });
        var service = new SignedMediaUrlService(config, options, clock);

        var projectId = Guid.NewGuid();
        var assetId = Guid.NewGuid();

        var assetUrl = service.BuildSignedAssetUrl(projectId, assetId);
        var query = HttpUtility.ParseQueryString(new Uri($"http://localhost{assetUrl}").Query);
        var expires = long.Parse(query["expires"]!);
        var sig = query["sig"]!;

        Assert.True(service.ValidateSignature(projectId, "asset", assetId.ToString("D"), expires, sig));
        Assert.False(service.ValidateSignature(Guid.NewGuid(), "asset", assetId.ToString("D"), expires, sig));
        Assert.False(service.ValidateSignature(projectId, "proxy", null, expires, sig));
        Assert.False(service.ValidateSignature(projectId, "asset", assetId.ToString("D"), expires + 1, sig));

        clock.Advance(TimeSpan.FromSeconds(301));
        Assert.False(service.ValidateSignature(projectId, "asset", assetId.ToString("D"), expires, sig));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
