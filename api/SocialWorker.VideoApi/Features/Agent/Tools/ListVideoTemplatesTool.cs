using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ListVideoTemplatesArgs(string? Search = null, Guid? ProjectId = null);

public sealed class ListVideoTemplatesTool : AgentToolBase<ListVideoTemplatesArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "search": { "type": "string", "description": "Optional keyword to filter templates by name or description (e.g. 'quote', 'metric', 'checklist', 'code')." }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public ListVideoTemplatesTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "list_video_templates";
    public override string Description => "Lists the user's Template Studio social card templates (quote cards, metric cards, checklist takeaways, announcement cards, code cards) with exact slot names, types, required flags, and canvas dimensions. Always call before render_video_template.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ListVideoTemplatesArgs args, AgentToolContext context)
    {
        var templates = await _assetService.ListTemplatesAsync(
            context.UserId,
            args.Search,
            context.CancellationToken);

        return new
        {
            count = templates.Count,
            templates
        };
    }
}
