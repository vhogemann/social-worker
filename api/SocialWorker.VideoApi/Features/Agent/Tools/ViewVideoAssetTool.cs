using System.Text.Json;
using System.Text.Json.Serialization;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ViewVideoAssetArgs(
    Guid AssetId,
    int MaxDimension = 512,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed record ViewVideoAssetContentItem(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("text")] string? Text,
    [property: JsonPropertyName("image_url")] ViewVideoAssetImageUrl? ImageUrl);

public sealed record ViewVideoAssetImageUrl(
    [property: JsonPropertyName("url")] string Url);

public sealed record ViewVideoAssetToolResult(
    VideoAssetInspectionResult Inspection,
    IReadOnlyList<ViewVideoAssetContentItem> Items,
    string Summary) : IImageToolResult
{
    public IReadOnlyList<ToolImagePayload> Images { get; } =
    [
        new ToolImagePayload(Inspection.Base64Data, Inspection.MimeType)
    ];

    public string ToDisplayText() => Summary;
}

public sealed class ViewVideoAssetTool : AgentToolBase<ViewVideoAssetArgs, ViewVideoAssetToolResult>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["assetId"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "assetId": { "type": "string", "description": "UUID of the visual asset in this project to inspect." },
        "maxDimension": { "type": "integer", "minimum": 256, "maximum": 1024, "default": 512 }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public ViewVideoAssetTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "view_video_asset";
    public override string Description => "Loads a generated, rendered, or imported visual asset image for multimodal visual inspection so you can verify legibility, text contrast, cropping, and recommended overlay layouts before placing it in the EDL.";
    public override bool RequiresVision => true;
    public override JsonElement Parameters => Schema;

    public override async Task<ViewVideoAssetToolResult> ExecuteAsync(ViewVideoAssetArgs args, AgentToolContext context)
    {
        if (args.AssetId == Guid.Empty)
        {
            throw new ArgumentException("assetId is required.");
        }

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);
        var maxDimension = Math.Clamp(args.MaxDimension, 256, 1024);

        var result = await _assetService.InspectAssetAsync(
            context.UserId,
            projectId,
            args.AssetId,
            maxDimension,
            versionId,
            context.CancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed inspecting visual asset.");
        }

        var inspection = result.Value;
        var summary = JsonSerializer.Serialize(new
        {
            assetId = inspection.AssetId,
            title = inspection.Title,
            kind = inspection.Kind.ToString(),
            width = inspection.Width,
            height = inspection.Height,
            mimeType = inspection.MimeType,
            recommendedLayouts = inspection.DisplayHint.RecommendedLayouts,
            visibilityWarning = inspection.DisplayHint.VisibilityWarning
        });

        var items = new List<ViewVideoAssetContentItem>
        {
            new(
                "text",
                $"Visual asset {inspection.AssetId} ({inspection.Title}, {inspection.Kind}, {inspection.Width}x{inspection.Height}). Recommended layouts: {string.Join(", ", inspection.DisplayHint.RecommendedLayouts)}.",
                null),
            new(
                "image_url",
                null,
                new ViewVideoAssetImageUrl($"data:{inspection.MimeType};base64,{inspection.Base64Data}"))
        };

        return new ViewVideoAssetToolResult(inspection, items, summary);
    }

    protected override ToolExecutionResult BuildResult(ViewVideoAssetToolResult result)
    {
        var extraMessages = new List<OpenAiModels.OpenAiMessage>
        {
            new()
            {
                Role = "tool",
                Content = result.Summary
            },
            new()
            {
                Role = "user",
                Content = result.Items.ToArray()
            }
        };

        return ToolExecutionResult.Success(result, extraMessages);
    }
}
