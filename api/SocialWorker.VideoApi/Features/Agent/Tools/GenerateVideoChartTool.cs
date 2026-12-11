using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Models;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record GenerateVideoChartArgs(
    string? Type = null,
    List<string>? Labels = null,
    List<ChartDataset>? Datasets = null,
    string? Title = null,
    string? Subtitle = null,
    string Theme = "dark",
    string? AspectRatio = null,
    bool CardStyle = true,
    ChartDatasourceSpec? Datasource = null,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class GenerateVideoChartTool : AgentToolBase<GenerateVideoChartArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "type": { "type": "string", "enum": ["line", "bar", "pie", "doughnut"] },
        "title": { "type": "string" },
        "subtitle": { "type": "string" },
        "theme": { "type": "string", "enum": ["dark", "light"] },
        "aspectRatio": { "type": "string", "enum": ["16:9", "9:16", "1:1"] },
        "labels": { "type": "array", "items": { "type": "string" } },
        "datasets": {
          "type": "array",
          "items": {
            "type": "object",
            "required": ["data"],
            "properties": {
              "label": { "type": "string" },
              "data": { "type": "array", "items": { "type": "number" } }
            }
          }
        },
        "datasource": {
          "type": "object",
          "properties": {
            "datasource": { "type": "string", "enum": ["stock_price", "fx_rate", "world_bank", "owid_chart"] },
            "ticker": { "type": "string" },
            "tickers": { "type": "array", "items": { "type": "string" } },
            "base": { "type": "string" },
            "target": { "type": "string" },
            "indicator": { "type": "string" },
            "slug": { "type": "string" },
            "countries": { "type": "array", "items": { "type": "string" } },
            "range": { "type": "string" }
          }
        }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public GenerateVideoChartTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "generate_video_chart";
    public override string Description => "Renders a statistical chart PNG overlay from manual labels/datasets or an open datasource (stock_price, fx_rate, world_bank, owid_chart) and attaches it as a visual asset.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(GenerateVideoChartArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.GenerateChartAsync(
            context.UserId,
            projectId,
            new GenerateVideoChartRequest(
                Type: args.Type,
                Labels: args.Labels,
                Datasets: args.Datasets,
                Title: args.Title,
                Subtitle: args.Subtitle,
                Theme: args.Theme,
                AspectRatio: args.AspectRatio,
                CardStyle: args.CardStyle,
                Datasource: args.Datasource,
                VersionId: versionId),
            context.CancellationToken);

        if (!result.IsSuccess || result.Asset is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed generating chart.");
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
