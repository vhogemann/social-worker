namespace SocialWorker.VisualClients.Search;

public sealed class SearchOptions
{
    public const string SectionName = "Search";

    public string Provider { get; set; } = "SearXng";
    public string BraveApiKey { get; set; } = string.Empty;
    public string SearXngBaseUrl { get; set; } = "http://searxng:8080";
}
