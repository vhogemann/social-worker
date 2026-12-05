using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VisualClients.Search;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record SearchVideoImagesArgs(
    string Query,
    int MaxResults = 8);

public sealed class SearchVideoImagesTool : AgentToolBase<SearchVideoImagesArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["query"],
      "properties": {
        "query": { "type": "string", "description": "Image search query for real photos, product screenshots, logos, or reference visuals." },
        "maxResults": { "type": "integer", "minimum": 1, "maximum": 12, "default": 8 }
      }
    }
    """);

    private readonly ISearchEngine _searchEngine;

    public SearchVideoImagesTool(ISearchEngine searchEngine)
    {
        _searchEngine = searchEngine;
    }

    public override string Name => "search_video_images";
    public override string Description => "Searches the web for real images, screenshots, or reference photos matching a query. Use import_video_image_from_url to download a selected URL into the video project.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(SearchVideoImagesArgs args, AgentToolContext context)
    {
        if (string.IsNullOrWhiteSpace(args.Query))
        {
            throw new ArgumentException("query is required.");
        }

        var maxResults = Math.Clamp(args.MaxResults, 1, 12);
        var results = await _searchEngine.SearchImagesAsync(args.Query.Trim(), context.CancellationToken);

        return new
        {
            query = args.Query.Trim(),
            images = results
                .Take(maxResults)
                .Select(r => new
                {
                    title = r.Title,
                    url = r.Url,
                    source = r.Snippet
                })
                .ToList()
        };
    }
}
