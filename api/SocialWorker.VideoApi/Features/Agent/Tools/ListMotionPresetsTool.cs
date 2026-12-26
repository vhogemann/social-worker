using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ListMotionPresetsArgs(Guid? ProjectId = null);

public sealed class ListMotionPresetsTool : AgentToolBase<ListMotionPresetsArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID." }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public ListMotionPresetsTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "list_motion_presets";
    public override string Description => "Lists curated animated transparent WebM overlay presets (lower thirds, stat counters, animated bar charts, callout cards, code reveals, chapter bumpers) and their input fields.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ListMotionPresetsArgs args, AgentToolContext context)
    {
        var presets = await _assetService.ListMotionPresetsAsync(context.CancellationToken);
        return new { presets };
    }
}
