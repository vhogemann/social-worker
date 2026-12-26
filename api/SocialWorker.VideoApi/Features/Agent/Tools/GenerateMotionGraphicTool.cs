using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record GenerateMotionGraphicArgs(
    string PresetId,
    Dictionary<string, JsonElement>? Props = null,
    string? Title = null,
    double? DurationSeconds = null,
    string Theme = "dark",
    string? AccentColor = null,
    string? AspectRatio = null,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class GenerateMotionGraphicTool : AgentToolBase<GenerateMotionGraphicArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["presetId", "props"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID to match aspect ratio." },
        "presetId": {
          "type": "string",
          "enum": ["lower_third", "stat_callout", "bar_chart", "callout_card", "code_reveal", "chapter_bumper"],
          "description": "Motion preset identifier. Call list_motion_presets to inspect required props."
        },
        "props": {
          "type": "object",
          "description": "Structured preset properties matching the preset schema."
        },
        "title": { "type": "string", "description": "Display title for the asset in the Visuals panel." },
        "durationSeconds": { "type": "number", "minimum": 1.0, "maximum": 15.0, "description": "Overlay clip duration in seconds." },
        "theme": { "type": "string", "enum": ["dark", "light"], "default": "dark" },
        "accentColor": { "type": "string", "description": "Optional hex color override (e.g. #38bdf8)." },
        "aspectRatio": { "type": "string", "enum": ["16:9", "9:16"] }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public GenerateMotionGraphicTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "generate_motion_graphic";
    public override string Description => "Renders an animated transparent WebM motion graphics overlay using a curated HyperFrames preset. Place the returned assetId on the timeline using layout 'fullscreen_transparent'.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(GenerateMotionGraphicArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.GenerateMotionGraphicAsync(
            context.UserId,
            projectId,
            new RenderVideoMotionGraphicRequest(
                PresetId: args.PresetId,
                Props: args.Props,
                Title: args.Title,
                DurationSeconds: args.DurationSeconds,
                Theme: args.Theme,
                AccentColor: args.AccentColor,
                AspectRatio: args.AspectRatio,
                VersionId: versionId),
            context.CancellationToken);

        return VideoToolSchemaHelper.FormatAssetResult(result, "Failed generating motion graphic overlay.");
    }
}
