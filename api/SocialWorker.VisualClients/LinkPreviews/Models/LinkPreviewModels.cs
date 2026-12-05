using System.Text.Json.Serialization;

namespace SocialWorker.VisualClients.LinkPreviews.Models;

public sealed record LinkPreviewMetadata(
    string Url,
    string Domain,
    string? SiteName,
    string? Title,
    string? Description,
    string? ImageUrl,
    string? FaviconUrl,
    string? PublishedDate,
    string? ThumbnailBase64,
    string? FaviconBase64);

public sealed record LinkPreviewFetchResult(
    bool IsSuccess,
    LinkPreviewMetadata Metadata,
    string? Warning);

public sealed record LinkCardRenderRequest
{
    [JsonPropertyName("url")]
    public string Url { get; init; } = string.Empty;

    [JsonPropertyName("domain")]
    public string Domain { get; init; } = string.Empty;

    [JsonPropertyName("siteName")]
    public string? SiteName { get; init; }

    [JsonPropertyName("headline")]
    public string Headline { get; init; } = string.Empty;

    [JsonPropertyName("excerpt")]
    public string? Excerpt { get; init; }

    [JsonPropertyName("highlightQuote")]
    public string? HighlightQuote { get; init; }

    [JsonPropertyName("badge")]
    public string? Badge { get; init; }

    [JsonPropertyName("publishedDate")]
    public string? PublishedDate { get; init; }

    [JsonPropertyName("layout")]
    public string Layout { get; init; } = "large";

    [JsonPropertyName("theme")]
    public string Theme { get; init; } = "dark";

    [JsonPropertyName("thumbnailBase64")]
    public string? ThumbnailBase64 { get; init; }

    [JsonPropertyName("faviconBase64")]
    public string? FaviconBase64 { get; init; }
}
