using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record GenerateVideoImageArgs(
    string Prompt,
    string? Title = null,
    string? Model = null,
    string? AspectRatio = null,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class GenerateVideoImageTool : AgentToolBase<GenerateVideoImageArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["prompt"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "prompt": { "type": "string", "description": "Detailed visual prompt for generating a B-roll or callout illustration." },
        "title": { "type": "string" },
        "model": { "type": "string" },
        "aspectRatio": { "type": "string", "enum": ["16:9", "9:16", "1:1"] }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public GenerateVideoImageTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "generate_video_image";
    public override string Description => "Generates an AI illustration/B-roll overlay image matching the video aspect ratio and saves it as a visual asset.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(GenerateVideoImageArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.GenerateImageAsync(
            context.UserId,
            projectId,
            new GenerateVideoImageRequest(
                Prompt: args.Prompt,
                Title: args.Title,
                Model: args.Model,
                AspectRatio: args.AspectRatio,
                VersionId: versionId),
            context.CancellationToken);

        if (!result.IsSuccess || result.Asset is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed generating image.");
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
