using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using SocialWorker.VisualClients.Charts.Models;

namespace SocialWorker.VisualClients.Charts.Datasources.Models;

public sealed record ChartDatasourceSpec(
    [property: JsonPropertyName("datasource")] string? Datasource = null,
    [property: JsonPropertyName("ticker")] string? Ticker = null,
    [property: JsonPropertyName("tickers")] IReadOnlyList<string>? Tickers = null,
    [property: JsonPropertyName("base")] string? BaseCurrency = null,
    [property: JsonPropertyName("target")] string? TargetCurrency = null,
    [property: JsonPropertyName("targets")] IReadOnlyList<string>? TargetCurrencies = null,
    [property: JsonPropertyName("indicator")] string? Indicator = null,
    [property: JsonPropertyName("slug")] string? Slug = null,
    [property: JsonPropertyName("countries")] IReadOnlyList<string>? Countries = null,
    [property: JsonPropertyName("range")] string? Range = null,
    [property: JsonPropertyName("startYear")] int? StartYear = null,
    [property: JsonPropertyName("endYear")] int? EndYear = null,
    [property: JsonPropertyName("normalize")] bool? Normalize = null,
    [property: JsonPropertyName("mode")] string? Mode = null,
    [property: JsonPropertyName("column")] string? Column = null)
{
    public string GetNormalizedDatasourceId() => (Datasource ?? string.Empty).Trim().ToLowerInvariant();
}

public sealed record ResolvedChartData(
    string DefaultChartType,
    string DefaultTitle,
    string DefaultSubtitle,
    IReadOnlyList<string> Labels,
    IReadOnlyList<ChartDataset> Datasets,
    string SourceAttribution);

public sealed record DatasourceDescriptor(
    string Id,
    string Name,
    string Description,
    string DefaultChartType,
    IReadOnlyList<string> Parameters,
    IReadOnlyDictionary<string, string> Aliases,
    object ExamplePayload);

public sealed record DatasourceResolutionResult(
    bool Success,
    ResolvedChartData? Data,
    string? Error)
{
    public static DatasourceResolutionResult Ok(ResolvedChartData data) =>
        new(true, data, null);

    public static DatasourceResolutionResult Fail(string error) =>
        new(false, null, error);
}
