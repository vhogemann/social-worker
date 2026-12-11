using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record GenerateVideoDiagramArgs(
    string Code,
    string? Title = null,
    string? Subtitle = null,
    string Theme = "dark",
    string? AspectRatio = null,
    bool CardStyle = true,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class GenerateVideoDiagramTool : AgentToolBase<GenerateVideoDiagramArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["code"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "code": { "type": "string", "description": "Mermaid diagram definition source." },
        "title": { "type": "string" },
        "subtitle": { "type": "string" },
        "theme": { "type": "string", "enum": ["dark", "light"] },
        "aspectRatio": { "type": "string", "enum": ["16:9", "9:16", "auto"] }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public GenerateVideoDiagramTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "generate_video_diagram";
    public override string Description => "Renders a Mermaid architecture or flowchart PNG overlay and attaches it as a visual asset to the video project.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(GenerateVideoDiagramArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.GenerateDiagramAsync(
            context.UserId,
            projectId,
            new GenerateVideoDiagramRequest(
                Code: args.Code,
                Title: args.Title,
                Subtitle: args.Subtitle,
                Theme: args.Theme,
                AspectRatio: args.AspectRatio,
                CardStyle: args.CardStyle,
                VersionId: versionId),
            context.CancellationToken);

        if (!result.IsSuccess || result.Asset is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed generating diagram.");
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
