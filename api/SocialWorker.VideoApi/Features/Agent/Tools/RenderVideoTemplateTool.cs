using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record RenderVideoTemplateArgs(
    string TemplateId,
    Dictionary<string, string>? Slots = null,
    string? Title = null,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class RenderVideoTemplateTool : AgentToolBase<RenderVideoTemplateArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["templateId"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "templateId": { "type": "string", "description": "Exact template UUID or exact template name from list_video_templates." },
        "slots": {
          "type": "object",
          "description": "Key-value mapping of template slot names to text values or image references (pass 'asset://<visualAssetId>' for generated project visual assets, or 'media://<mediaAssetId>' for library images).",
          "additionalProperties": { "type": "string" }
        },
        "title": { "type": "string", "description": "Optional display title for this rendered social card asset." }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public RenderVideoTemplateTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "render_video_template";
    public override string Description => "Renders a Template Studio social card template with slot values (text slots or asset://<visualAssetId> for image slots) and attaches the rendered PNG as a visual asset overlay for the video project.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(RenderVideoTemplateArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.RenderTemplateAsync(
            context.UserId,
            projectId,
            new RenderVideoTemplateRequest(
                TemplateId: args.TemplateId,
                Slots: args.Slots,
                Title: args.Title,
                VersionId: versionId),
            context.CancellationToken);

        if (!result.IsSuccess || result.Asset is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed rendering template.");
        }

        var displayHint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            result.Asset.Width,
            result.Asset.Height,
            result.Asset.Kind,
            result.ProjectAspectRatio);

        return new
        {
            assetId = result.Asset.Id,
            kind = result.Asset.Kind.ToString(),
            title = result.Asset.Title,
            signedUrl = result.Asset.SignedUrl,
            filePath = result.FilePath,
            width = result.Asset.Width,
            height = result.Asset.Height,
            renderedSizes = new
            {
                fullscreen = displayHint.Fullscreen,
                split_top = displayHint.SplitTop,
                pip = displayHint.Pip,
                lower_third = displayHint.LowerThird
            },
            recommendedLayouts = displayHint.RecommendedLayouts,
            visibilityWarning = displayHint.VisibilityWarning
        };
    }
}
