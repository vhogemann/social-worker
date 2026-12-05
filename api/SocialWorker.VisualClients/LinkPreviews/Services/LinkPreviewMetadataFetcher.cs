using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SocialWorker.VisualClients.LinkPreviews.Models;

namespace SocialWorker.VisualClients.LinkPreviews.Services;

public interface ILinkPreviewMetadataFetcher
{
    Task<LinkPreviewFetchResult> FetchAsync(
        string url,
        bool includeImages = true,
        string? overrideImageUrl = null,
        CancellationToken ct = default);

    Task<string?> FetchImageAsBase64Async(
        string imageUrl,
        int maxBytes = 8 * 1024 * 1024,
        CancellationToken ct = default);
}

public sealed class LinkPreviewMetadataFetcher : ILinkPreviewMetadataFetcher
{
    public const string HttpClientName = "LinkPreviewFetcher";
    private const int MaxHtmlBytes = 2 * 1024 * 1024;
    private const int MaxFaviconBytes = 512 * 1024;
    private const int MaxRedirects = 4;

    private static readonly Regex MetaTagRegex = new(
        @"<meta\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex LinkTagRegex = new(
        @"<link\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex TitleTagRegex = new(
        @"<title\b[^>]*>(.*?)</title>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex AttrRegex = new(
        @"([a-zA-Z0-9_:\-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly HashSet<string> AllowedImageMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png",
        "image/jpeg",
        "image/jpg",
        "image/webp",
        "image/gif",
        "image/x-icon",
        "image/vnd.microsoft.icon"
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<LinkPreviewMetadataFetcher> _logger;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>>? _dnsResolver;

    public LinkPreviewMetadataFetcher(
        IHttpClientFactory httpClientFactory,
        ILogger<LinkPreviewMetadataFetcher> logger,
        Func<string, CancellationToken, Task<IPAddress[]>>? dnsResolver = null)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _logger = logger;
        _dnsResolver = dnsResolver;
    }

    public async Task<LinkPreviewFetchResult> FetchAsync(
        string url,
        bool includeImages = true,
        string? overrideImageUrl = null,
        CancellationToken ct = default)
    {
        if (!TryValidatePublicHttpUrl(url, out var startUri, out var validationError))
        {
            var fallbackDomain = Uri.TryCreate(url, UriKind.Absolute, out var parsed) ? StripWww(parsed.Host) : "link";
            return new LinkPreviewFetchResult(
                false,
                new LinkPreviewMetadata(url?.Trim() ?? string.Empty, fallbackDomain, null, null, null, null, null, null, null, null),
                validationError);
        }

        var domain = StripWww(startUri.Host);
        var defaultFaviconUrl = $"{startUri.Scheme}://{startUri.Authority}/favicon.ico";

        try
        {
            var (finalUri, html, fetchError) = await FetchHtmlFollowingSafeRedirectsAsync(startUri, ct);
            if (html is null)
            {
                string? fallbackThumb = null;
                if (includeImages && !string.IsNullOrWhiteSpace(overrideImageUrl))
                {
                    fallbackThumb = await FetchImageAsBase64Async(overrideImageUrl, ct: ct);
                }

                return new LinkPreviewFetchResult(
                    false,
                    new LinkPreviewMetadata(
                        finalUri.ToString(),
                        StripWww(finalUri.Host),
                        null,
                        null,
                        null,
                        overrideImageUrl,
                        defaultFaviconUrl,
                        null,
                        fallbackThumb,
                        null),
                    fetchError ?? "Failed to fetch page metadata.");
            }

            var parsed = ParseHtmlMetadata(finalUri, html);
            var resolvedImageUrl = !string.IsNullOrWhiteSpace(overrideImageUrl)
                ? overrideImageUrl.Trim()
                : parsed.ImageUrl;
            var resolvedFaviconUrl = parsed.FaviconUrl ?? defaultFaviconUrl;

            string? thumbBase64 = null;
            string? faviconBase64 = null;
            if (includeImages)
            {
                var thumbTask = !string.IsNullOrWhiteSpace(resolvedImageUrl)
                    ? FetchImageAsBase64Async(resolvedImageUrl, 8 * 1024 * 1024, ct)
                    : Task.FromResult<string?>(null);
                var favTask = !string.IsNullOrWhiteSpace(resolvedFaviconUrl)
                    ? FetchImageAsBase64Async(resolvedFaviconUrl, MaxFaviconBytes, ct)
                    : Task.FromResult<string?>(null);

                await Task.WhenAll(thumbTask, favTask);
                thumbBase64 = await thumbTask;
                faviconBase64 = await favTask;
            }

            return new LinkPreviewFetchResult(
                true,
                new LinkPreviewMetadata(
                    finalUri.ToString(),
                    StripWww(finalUri.Host),
                    parsed.SiteName,
                    parsed.Title,
                    parsed.Description,
                    resolvedImageUrl,
                    resolvedFaviconUrl,
                    parsed.PublishedDate,
                    thumbBase64,
                    faviconBase64),
                null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Link preview fetch failed for {Url}.", url);
            return new LinkPreviewFetchResult(
                false,
                new LinkPreviewMetadata(startUri.ToString(), domain, null, null, null, overrideImageUrl, defaultFaviconUrl, null, null, null),
                $"Could not fetch URL metadata ({ex.Message}). You can provide a headline manually.");
        }
    }

    public async Task<string?> FetchImageAsBase64Async(
        string imageUrl,
        int maxBytes = 8 * 1024 * 1024,
        CancellationToken ct = default)
    {
        if (!TryValidatePublicHttpUrl(imageUrl, out var uri, out _))
        {
            return null;
        }

        try
        {
            var currentUri = uri;
            for (var hop = 0; hop <= MaxRedirects; hop++)
            {
                await EnsureHostResolvesPublicAsync(currentUri.Host, ct);
                using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
                req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (compatible; SocialWorkerLinkPreview/1.0)");
                using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

                if (IsRedirectStatus(resp.StatusCode) && resp.Headers.Location is not null)
                {
                    var nextUri = resp.Headers.Location.IsAbsoluteUri
                        ? resp.Headers.Location
                        : new Uri(currentUri, resp.Headers.Location);
                    if (!TryValidatePublicHttpUrl(nextUri.ToString(), out var safeNext, out _))
                    {
                        return null;
                    }
                    currentUri = safeNext;
                    continue;
                }

                if (!resp.IsSuccessStatusCode)
                {
                    return null;
                }

                var mime = resp.Content.Headers.ContentType?.MediaType;
                if (!string.IsNullOrWhiteSpace(mime) && !AllowedImageMimeTypes.Contains(mime))
                {
                    return null;
                }

                if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > maxBytes)
                {
                    return null;
                }

                var bytes = await ReadBoundedBytesAsync(resp.Content, maxBytes, ct);
                if (bytes is null || bytes.Length == 0)
                {
                    return null;
                }

                return Convert.ToBase64String(bytes);
            }

            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Image download skipped for {ImageUrl}.", imageUrl);
            return null;
        }
    }

    private async Task<(Uri FinalUri, string? Html, string? Error)> FetchHtmlFollowingSafeRedirectsAsync(
        Uri startUri,
        CancellationToken ct)
    {
        var currentUri = startUri;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            await EnsureHostResolvesPublicAsync(currentUri.Host, ct);
            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
            req.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");

            using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (IsRedirectStatus(resp.StatusCode) && resp.Headers.Location is not null)
            {
                var nextUri = resp.Headers.Location.IsAbsoluteUri
                    ? resp.Headers.Location
                    : new Uri(currentUri, resp.Headers.Location);
                if (!TryValidatePublicHttpUrl(nextUri.ToString(), out var safeNext, out var err))
                {
                    return (currentUri, null, err ?? "Blocked unsafe redirect target.");
                }
                currentUri = safeNext;
                continue;
            }

            if (!resp.IsSuccessStatusCode)
            {
                return (currentUri, null, $"Site returned HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}. Provide a manual headline to continue.");
            }

            var mediaType = resp.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "text/html";
            if (!mediaType.Contains("html") && !mediaType.StartsWith("text/", StringComparison.Ordinal))
            {
                return (currentUri, null, $"URL returned '{mediaType}' rather than an HTML page.");
            }

            var bytes = await ReadBoundedBytesAsync(resp.Content, MaxHtmlBytes, ct);
            if (bytes is null)
            {
                return (currentUri, null, "Response exceeded maximum allowed HTML size.");
            }

            var encoding = ResolveEncoding(resp.Content.Headers.ContentType?.CharSet);
            var html = encoding.GetString(bytes);
            return (currentUri, html, null);
        }

        return (currentUri, null, "Too many redirects while fetching URL.");
    }

    private async Task EnsureHostResolvesPublicAsync(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out var directIp))
        {
            if (IsDisallowedIpAddress(directIp))
            {
                throw new InvalidOperationException($"Blocked private IP address {directIp}.");
            }
            return;
        }

        IPAddress[] addresses;
        if (_dnsResolver is not null)
        {
            addresses = await _dnsResolver(host, ct);
        }
        else
        {
            addresses = await Dns.GetHostAddressesAsync(host, ct);
        }

        foreach (var addr in addresses)
        {
            if (IsDisallowedIpAddress(addr))
            {
                throw new InvalidOperationException($"Host resolves to private/loopback IP address {addr}.");
            }
        }
    }

    public static bool TryValidatePublicHttpUrl(string? rawUrl, out Uri uri, out string? error)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var parsed))
        {
            error = "URL must be a valid http:// or https:// address.";
            return false;
        }

        if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
        {
            error = "Only http:// and https:// URLs are supported.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parsed.Host))
        {
            error = "URL must include a valid host.";
            return false;
        }

        var host = parsed.Host.Trim();
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            error = "Localhost and internal hostnames are not permitted.";
            return false;
        }

        if (IPAddress.TryParse(host, out var ip) && IsDisallowedIpAddress(ip))
        {
            error = "Private or loopback IP addresses are not permitted.";
            return false;
        }

        uri = parsed;
        error = null;
        return true;
    }

    private static bool IsDisallowedIpAddress(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None))
        {
            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ip.GetAddressBytes();
            if (bytes[0] == 10 || bytes[0] == 127 || bytes[0] == 0) return true;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
            if (bytes[0] == 192 && bytes[1] == 168) return true;
            if (bytes[0] == 169 && bytes[1] == 254) return true;
        }
        else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast)
            {
                return true;
            }
            var bytes = ip.GetAddressBytes();
            if ((bytes[0] & 0xFE) == 0xFC) return true;
            if (ip.IsIPv4MappedToIPv6)
            {
                return IsDisallowedIpAddress(ip.MapToIPv4());
            }
        }

        return false;
    }

    private static (string? Title, string? Description, string? SiteName, string? ImageUrl, string? FaviconUrl, string? PublishedDate) ParseHtmlMetadata(
        Uri baseUri,
        string html)
    {
        var metaValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in MetaTagRegex.Matches(html))
        {
            var attrs = ParseAttributes(m.Value);
            var key = attrs.GetValueOrDefault("property") ?? attrs.GetValueOrDefault("name") ?? attrs.GetValueOrDefault("itemprop");
            var val = attrs.GetValueOrDefault("content");
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(val) && !metaValues.ContainsKey(key.Trim()))
            {
                metaValues[key.Trim()] = CleanHtmlText(val);
            }
        }

        string? faviconHref = null;
        foreach (Match m in LinkTagRegex.Matches(html))
        {
            var attrs = ParseAttributes(m.Value);
            var rel = attrs.GetValueOrDefault("rel")?.ToLowerInvariant() ?? string.Empty;
            var href = attrs.GetValueOrDefault("href");
            if (!string.IsNullOrWhiteSpace(href)
                && (rel == "icon" || rel == "shortcut icon" || rel == "apple-touch-icon" || rel.Split(' ').Contains("icon")))
            {
                faviconHref = WebUtility.HtmlDecode(href.Trim());
                if (rel == "apple-touch-icon" || rel == "icon")
                {
                    break;
                }
            }
        }

        string? titleTag = null;
        var titleMatch = TitleTagRegex.Match(html);
        if (titleMatch.Success)
        {
            titleTag = CleanHtmlText(Regex.Replace(titleMatch.Groups[1].Value, "<[^>]+>", string.Empty));
        }

        var title = FirstNonEmpty(
            metaValues.GetValueOrDefault("og:title"),
            metaValues.GetValueOrDefault("twitter:title"),
            titleTag);

        var description = FirstNonEmpty(
            metaValues.GetValueOrDefault("og:description"),
            metaValues.GetValueOrDefault("twitter:description"),
            metaValues.GetValueOrDefault("description"));

        var siteName = FirstNonEmpty(
            metaValues.GetValueOrDefault("og:site_name"),
            metaValues.GetValueOrDefault("application-name"));

        var rawImage = FirstNonEmpty(
            metaValues.GetValueOrDefault("og:image:secure_url"),
            metaValues.GetValueOrDefault("og:image"),
            metaValues.GetValueOrDefault("twitter:image:src"),
            metaValues.GetValueOrDefault("twitter:image"));

        var rawDate = FirstNonEmpty(
            metaValues.GetValueOrDefault("article:published_time"),
            metaValues.GetValueOrDefault("og:updated_time"),
            metaValues.GetValueOrDefault("pubdate"),
            metaValues.GetValueOrDefault("datePublished"),
            metaValues.GetValueOrDefault("date"));

        return (
            title,
            description,
            siteName,
            ResolveAbsoluteUrl(baseUri, rawImage),
            ResolveAbsoluteUrl(baseUri, faviconHref),
            FormatPublishedDate(rawDate));
    }

    private static Dictionary<string, string> ParseAttributes(string tag)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in AttrRegex.Matches(tag))
        {
            var name = m.Groups[1].Value;
            var val = m.Groups[2].Success ? m.Groups[2].Value
                : m.Groups[3].Success ? m.Groups[3].Value
                : m.Groups[4].Value;
            if (!dict.ContainsKey(name))
            {
                dict[name] = val;
            }
        }
        return dict;
    }

    private static string CleanHtmlText(string raw)
    {
        var decoded = WebUtility.HtmlDecode(raw);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    private static string? FirstNonEmpty(params string?[] candidates)
    {
        foreach (var c in candidates)
        {
            if (!string.IsNullOrWhiteSpace(c))
            {
                return c.Trim();
            }
        }
        return null;
    }

    private static string? ResolveAbsoluteUrl(Uri baseUri, string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }
        var trimmed = rawUrl.Trim();
        if (Uri.TryCreate(baseUri, trimmed, out var resolved)
            && (resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps))
        {
            return resolved.ToString();
        }
        return null;
    }

    private static string? FormatPublishedDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        if (DateTimeOffset.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
        {
            return dt.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        }
        return raw.Trim().Length > 40 ? raw.Trim()[..40] : raw.Trim();
    }

    private static string StripWww(string host)
        => host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;

    private static bool IsRedirectStatus(HttpStatusCode code)
        => code is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static Encoding ResolveEncoding(string? charset)
    {
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try
            {
                return Encoding.GetEncoding(charset.Trim('"', ' '));
            }
            catch
            {
            }
        }
        return Encoding.UTF8;
    }

    private static async Task<byte[]?> ReadBoundedBytesAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buffer = new byte[16 * 1024];
        var total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                return null;
            }
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }
}
