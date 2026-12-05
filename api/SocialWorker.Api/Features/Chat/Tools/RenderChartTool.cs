using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.Api.Features.Charts.Models;
using SocialWorker.Api.Features.Charts.Services;

namespace SocialWorker.Api.Features.Chat.Tools;

public sealed record RenderChartDatasetArgs(
    [property: JsonPropertyName("label")] string? Label,
    [property: JsonPropertyName("data")] IReadOnlyList<double> Data,
    [property: JsonPropertyName("backgroundColor")] object? BackgroundColor = null,
    [property: JsonPropertyName("borderColor")] object? BorderColor = null,
    [property: JsonPropertyName("fill")] bool? Fill = null);

public sealed record RenderChartArgs(
    [property: JsonPropertyName("type")] string? Type = null,
    [property: JsonPropertyName("labels")] IReadOnlyList<string>? Labels = null,
    [property: JsonPropertyName("datasets")] IReadOnlyList<RenderChartDatasetArgs>? Datasets = null,
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("subtitle")] string? Subtitle = null,
    [property: JsonPropertyName("theme")] string? Theme = "dark",
    [property: JsonPropertyName("aspect_ratio")] string? AspectRatio = "16:9",
    [property: JsonPropertyName("card_style")] bool? CardStyle = true,
    [property: JsonPropertyName("datasource")] ChartDatasourceSpec? Datasource = null);

public sealed record RenderChartToolResult(
    bool Success,
    Guid? MediaAssetId,
    string? MarkdownTag,
    string Message,
    string? Error = null) : IChatToolResult
{
    public static implicit operator string(RenderChartToolResult result) => result.ToDisplayText();
    public string ToDisplayText() => Message;
}

public sealed class RenderChartTool : ChatToolBase<RenderChartArgs, RenderChartToolResult>
{
    private readonly ChartService _chartService;

    public RenderChartTool(ChartService chartService)
    {
        _chartService = chartService;
    }

    public override string Name => "render_chart";
    public override string Description =>
        "Renders statistical or numerical data into a high-DPI social media chart image (Bar, Horizontal Bar, Line, Area, or Doughnut/Pie) and attaches it to the active draft as a media asset. " +
        "Either provide explicit 'type', 'labels', and 'datasets', OR provide a 'datasource' object (stock_price, fx_rate, world_bank, owid_chart) to automatically fetch real-world data with attribution. " +
        "Returns a markdown image reference (![Title](media://...)) that you can place into the thread text or segment.";

    public override JsonElement Parameters { get; } = JsonDocument.Parse("""
        {
          "type": "object",
          "properties": {
            "datasource": {
              "type": "object",
              "description": "Optional live open data source specification instead of manual labels/datasets.",
              "properties": {
                "datasource": {
                  "type": "string",
                  "enum": ["stock_price", "fx_rate", "world_bank", "owid_chart"],
                  "description": "Open datasource identifier."
                },
                "ticker": { "type": "string", "description": "Single stock/index ticker for stock_price (e.g. NVDA, PETR4.SA, ^GSPC)." },
                "tickers": { "type": "array", "items": { "type": "string" }, "description": "Multiple tickers to compare for stock_price." },
                "base": { "type": "string", "description": "Base ISO3 currency for fx_rate (default USD)." },
                "target": { "type": "string", "description": "Target ISO3 currency for fx_rate (e.g. BRL, EUR)." },
                "targets": { "type": "array", "items": { "type": "string" }, "description": "Multiple target currencies for fx_rate." },
                "indicator": { "type": "string", "description": "World Bank alias (inflation, gdp, gdp_per_capita, gdp_growth, unemployment, population, co2_per_capita, internet_users, life_expectancy) or WDI code." },
                "slug": { "type": "string", "description": "OWID Grapher slug or alias (co2_emissions, life_expectancy, renewable_electricity, solar_pv_prices, internet_users, gdp_per_capita)." },
                "countries": { "type": "array", "items": { "type": "string" }, "description": "ISO3 country codes for world_bank or owid_chart." },
                "range": { "type": "string", "enum": ["1mo", "3mo", "6mo", "1y", "2y", "5y", "ytd"], "description": "Time range for stock_price and fx_rate (default 6mo)." },
                "startYear": { "type": "integer", "description": "Optional start year for world_bank and owid_chart." },
                "endYear": { "type": "integer", "description": "Optional end year for world_bank and owid_chart." },
                "normalize": { "type": "boolean", "description": "Normalize series to % change from start of window." },
                "mode": { "type": "string", "enum": ["timeseries", "latest_bar"], "description": "Display mode for world_bank and owid_chart (default timeseries)." },
                "column": { "type": "string", "description": "Optional metric column name for multi-column owid_chart CSVs." }
              },
              "required": ["datasource"]
            },
            "type": {
              "type": "string",
              "enum": ["bar", "horizontal_bar", "line", "area", "doughnut", "pie"],
              "description": "Chart type. Required for manual charts; optional override when using datasource."
            },
            "labels": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Category or time period labels along the primary axis (required when datasource is not set)."
            },
            "datasets": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "label": { "type": "string", "description": "Series name (e.g. 'Revenue', 'Active Users')." },
                  "data": {
                    "type": "array",
                    "items": { "type": "number" },
                    "description": "Numerical values corresponding to the labels array."
                  },
                  "backgroundColor": {
                    "description": "Optional hex color or array of hex colors (e.g. '#6366f1' or ['#6366f1', '#10b981'])."
                  },
                  "borderColor": {
                    "description": "Optional border hex color."
                  },
                  "fill": {
                    "type": "boolean",
                    "description": "Whether to fill area under line charts."
                  }
                },
                "required": ["data"]
              },
              "description": "Data series to plot (required when datasource is not set)."
            },
            "title": {
              "type": "string",
              "description": "Chart card header title (optional override when using datasource)."
            },
            "subtitle": {
              "type": "string",
              "description": "Optional subtitle, measurement unit, or data source note."
            },
            "theme": {
              "type": "string",
              "enum": ["dark", "light"],
              "description": "Visual theme for card background and axes. Defaults to 'dark'."
            },
            "aspect_ratio": {
              "type": "string",
              "enum": ["16:9", "1:1", "4:5"],
              "description": "Target social aspect ratio. Defaults to '16:9'."
            },
            "card_style": {
              "type": "boolean",
              "description": "Whether to wrap the chart inside a styled social card container with headers, borders, and margins. Defaults to true."
            }
          }
        }
        """).RootElement.Clone();

    public override async Task<RenderChartToolResult> ExecuteAsync(RenderChartArgs args, Models.ToolExecutionContext context)
    {
        if (context.DraftId is null)
        {
            return new RenderChartToolResult(false, null, null, "Error: An active draft is required to render and attach a chart.", "No active draft.");
        }

        if (args.Datasource == null)
        {
            if (string.IsNullOrWhiteSpace(args.Type))
            {
                return new RenderChartToolResult(false, null, null, "Error: Chart type is required when datasource is not provided.", "Chart type is required.");
            }

            if (args.Labels is null || args.Labels.Count == 0)
            {
                return new RenderChartToolResult(false, null, null, "Error: Chart labels array cannot be empty when datasource is not provided.", "Labels cannot be empty.");
            }

            if (args.Datasets is null || args.Datasets.Count == 0)
            {
                return new RenderChartToolResult(false, null, null, "Error: Chart datasets array cannot be empty when datasource is not provided.", "Datasets cannot be empty.");
            }
        }

        var domainDatasets = (args.Datasets ?? Array.Empty<RenderChartDatasetArgs>())
            .Select(d => new ChartDataset(
                d.Label,
                d.Data,
                d.BackgroundColor,
                d.BorderColor,
                d.Fill))
            .ToList();

        var request = new ChartRenderRequest(
            args.Type,
            args.Labels,
            domainDatasets.Count > 0 ? domainDatasets : null,
            args.Title,
            args.Subtitle,
            args.Theme ?? "dark",
            args.AspectRatio ?? "16:9",
            args.CardStyle ?? true,
            args.Datasource);

        var result = await _chartService.RenderAndAttachChartAsync(
            context.UserId,
            context.DraftId.Value,
            request,
            context.CancellationToken);

        if (!result.Success)
        {
            return new RenderChartToolResult(false, null, null, result.Message, result.Error);
        }

        return new RenderChartToolResult(true, result.MediaAssetId, result.MarkdownTag, result.Message);
    }
}
