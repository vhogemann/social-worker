using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

internal static class VideoToolSchemaHelper
{
    public static Guid ResolveProjectId(Guid? explicitProjectId, AgentToolContext context)
    {
        var projectId = explicitProjectId ?? context.ResourceId;
        if (!projectId.HasValue || projectId.Value == Guid.Empty)
        {
            throw new InvalidOperationException("projectId is required either as an argument or resource context.");
        }

        return projectId.Value;
    }

    public static JsonElement ParseSchema(string schemaJson)
    {
        using var doc = JsonDocument.Parse(schemaJson);
        return doc.RootElement.Clone();
    }

    public static object FormatAssetResult(VisualAssetOperationResult result, string fallbackError)
    {
        if (!result.IsSuccess || result.Asset is null)
        {
            throw new InvalidOperationException(result.Error ?? fallbackError);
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
