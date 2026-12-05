using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VisualClients.Search;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record VideoWebSearchArgs(
    string Query,
    int MaxResults = 5);

public sealed class VideoWebSearchTool : AgentToolBase<VideoWebSearchArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["query"],
      "properties": {
        "query": { "type": "string", "description": "Web search query for facts, documentation, benchmarks, quotes, or context." },
        "maxResults": { "type": "integer", "minimum": 1, "maximum": 10, "default": 5 }
      }
    }
    """);

    private readonly ISearchEngine _searchEngine;

    public VideoWebSearchTool(ISearchEngine searchEngine)
    {
        _searchEngine = searchEngine;
    }

    public override string Name => "web_search";
    public override string Description => "Searches the web for live facts, statistics, quotes, documentation, or current context to verify claims or enrich visual cards and scripts.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(VideoWebSearchArgs args, AgentToolContext context)
    {
        if (string.IsNullOrWhiteSpace(args.Query))
        {
            throw new ArgumentException("query is required.");
        }

        var maxResults = Math.Clamp(args.MaxResults, 1, 10);
        var results = await _searchEngine.SearchAsync(args.Query.Trim(), context.CancellationToken);

        return new
        {
            query = args.Query.Trim(),
            results = results
                .Take(maxResults)
                .Select(r => new
                {
                    title = r.Title,
                    url = r.Url,
                    snippet = r.Snippet
                })
                .ToList()
        };
    }
}
