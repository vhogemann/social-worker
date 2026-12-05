using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.VisualClients.LinkPreviews.Services;

namespace SocialWorker.VisualClients.Tests;

public class LinkPreviewMetadataFetcherTests
{
    [Fact]
    public async Task FetchAsync_ParsesOgTagsReversedAttributesEntitiesRelativeUrlsAndImages()
    {
        var html = """
        <html>
          <head>
            <title>Fallback Title</title>
            <meta content="Ars Technica &amp; Co" property="og:site_name" />
            <meta property="og:title" content="Linux 7.0 &quot;Phoenix&quot; Released" />
            <meta content='Speedups across ARM and x86 laptops.' name='description' />
            <meta property="og:image" content="/assets/hero-banner.png" />
            <meta property="article:published_time" content="2026-12-05T08:00:00Z" />
            <link rel="shortcut icon" href="/favicon-32.png" />
          </head>
        </html>
        """;

        var pngBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4 };
        var icoBytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 5, 6 };

        var factory = new StubHttpClientFactory(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url == "https://www.example.com/news/post")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(html, Encoding.UTF8, "text/html")
                };
            }
            if (url == "https://www.example.com/assets/hero-banner.png")
            {
                var resp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(pngBytes)
                };
                resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                return resp;
            }
            if (url == "https://www.example.com/favicon-32.png")
            {
                var resp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(icoBytes)
                };
                resp.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                return resp;
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var fetcher = new LinkPreviewMetadataFetcher(
            factory,
            NullLogger<LinkPreviewMetadataFetcher>.Instance,
            dnsResolver: (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));

        var res = await fetcher.FetchAsync("https://www.example.com/news/post");

        Assert.True(res.IsSuccess);
        Assert.Null(res.Warning);
        Assert.Equal("example.com", res.Metadata.Domain);
        Assert.Equal("Ars Technica & Co", res.Metadata.SiteName);
        Assert.Equal("Linux 7.0 \"Phoenix\" Released", res.Metadata.Title);
        Assert.Equal("Speedups across ARM and x86 laptops.", res.Metadata.Description);
        Assert.Equal("https://www.example.com/assets/hero-banner.png", res.Metadata.ImageUrl);
        Assert.Equal("https://www.example.com/favicon-32.png", res.Metadata.FaviconUrl);
        Assert.Equal("Dec 5, 2026", res.Metadata.PublishedDate);
        Assert.Equal(Convert.ToBase64String(pngBytes), res.Metadata.ThumbnailBase64);
        Assert.Equal(Convert.ToBase64String(icoBytes), res.Metadata.FaviconBase64);
    }

    [Theory]
    [InlineData("http://localhost:8080/secret")]
    [InlineData("http://127.0.0.1/admin")]
    [InlineData("http://10.0.0.5/internal")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("ftp://example.com/file")]
    public async Task FetchAsync_BlocksSsrfLocalPrivateAndNonHttpUrls(string unsafeUrl)
    {
        var called = false;
        var factory = new StubHttpClientFactory(_ =>
        {
            called = true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var fetcher = new LinkPreviewMetadataFetcher(factory, NullLogger<LinkPreviewMetadataFetcher>.Instance);
        var res = await fetcher.FetchAsync(unsafeUrl);

        Assert.False(res.IsSuccess);
        Assert.NotNull(res.Warning);
        Assert.False(called);
    }

    [Fact]
    public async Task FetchAsync_BlocksPrivateDnsAndReturnsGracefulWarningOnHttp403()
    {
        var privateDnsFactory = new StubHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var privateDnsFetcher = new LinkPreviewMetadataFetcher(
            privateDnsFactory,
            NullLogger<LinkPreviewMetadataFetcher>.Instance,
            dnsResolver: (_, _) => Task.FromResult(new[] { IPAddress.Parse("192.168.1.50") }));

        var dnsBlocked = await privateDnsFetcher.FetchAsync("https://rebind.example.com/article");
        Assert.False(dnsBlocked.IsSuccess);
        Assert.Contains("private", dnsBlocked.Warning!, StringComparison.OrdinalIgnoreCase);

        var forbiddenFactory = new StubHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            ReasonPhrase = "Forbidden"
        });
        var forbiddenFetcher = new LinkPreviewMetadataFetcher(
            forbiddenFactory,
            NullLogger<LinkPreviewMetadataFetcher>.Instance,
            dnsResolver: (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));

        var res403 = await forbiddenFetcher.FetchAsync("https://paywall.example.com/story");
        Assert.False(res403.IsSuccess);
        Assert.Contains("403", res403.Warning!);
        Assert.Equal("paywall.example.com", res403.Metadata.Domain);
    }

    private sealed class StubHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(handler));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}
