using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ImportVideoImageFromUrlArgs(
    string Url,
    string? Title = null,
    bool FormatToAspectRatio = false,
    string? AspectRatio = null,
    string FitMode = "blur_padding",
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class ImportVideoImageFromUrlTool : AgentToolBase<ImportVideoImageFromUrlArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["url"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "url": { "type": "string", "description": "Public HTTP or HTTPS image URL to import into the video project." },
        "title": { "type": "string" },
        "formatToAspectRatio": { "type": "boolean", "default": false, "description": "Whether to format the image into a target aspect ratio canvas (e.g., 9:16 blur padding)." },
        "aspectRatio": { "type": "string", "enum": ["16:9", "9:16", "1:1"] },
        "fitMode": { "type": "string", "enum": ["blur_padding", "center_crop", "contain"], "default": "blur_padding" }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public ImportVideoImageFromUrlTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "import_video_image_from_url";
    public override string Description => "Downloads and sanitizes a public HTTP/HTTPS image URL into the video project's visual assets so it can be placed as an overlay or inspected with view_video_asset.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ImportVideoImageFromUrlArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.ImportImageFromUrlAsync(
            context.UserId,
            projectId,
            new ImportVideoImageRequest(
                Url: args.Url,
                Title: args.Title,
                FormatToAspectRatio: args.FormatToAspectRatio,
                AspectRatio: args.AspectRatio,
                FitMode: args.FitMode,
                VersionId: versionId),
            context.CancellationToken);

        return VideoToolSchemaHelper.FormatAssetResult(result, "Failed importing image from URL.");
    }
}
