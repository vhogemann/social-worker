using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Models;

namespace SocialWorker.VisualClients.Charts.Datasources.Services;

public sealed class OwidChartDatasourceProvider : IChartDatasourceProvider
{
    private static readonly Regex SlugRegex = new(@"^[a-z0-9][a-z0-9\-]{1,120}$", RegexOptions.Compiled);
    private static readonly Regex CountryRegex = new(@"^[A-Z0-9_]{2,20}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> SlugAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["co2_emissions"] = "annual-co2-emissions-per-country",
        ["life_expectancy"] = "life-expectancy",
        ["renewable_electricity"] = "share-electricity-renewables",
        ["solar_pv_prices"] = "solar-pv-prices",
        ["internet_users"] = "share-of-individuals-using-the-internet",
        ["gdp_per_capita"] = "gdp-per-capita-worldbank",
    };

    private readonly HttpClient _httpClient;

    public OwidChartDatasourceProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "owid_chart";

    public TimeSpan CacheTtl => TimeSpan.FromMinutes(60);

    public DatasourceDescriptor Descriptor { get; } = new(
        Id: "owid_chart",
        Name: "Our World in Data (Grapher)",
        Description: "Curated global research datasets across energy, climate, health, demographics, and technology from Our World in Data.",
        DefaultChartType: "line",
        Parameters: new[] { "slug", "countries (ISO3 list, optional)", "startYear", "endYear", "column", "mode (timeseries|latest_bar)" },
        Aliases: new Dictionary<string, string>(SlugAliases),
        ExamplePayload: new
        {
            datasource = "owid_chart",
            slug = "co2_emissions",
            countries = new[] { "USA", "BRA", "DEU", "CHN" },
            startYear = 2005
        });

    public async Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(spec.Slug))
        {
            return DatasourceResolutionResult.Fail("owid_chart requires 'slug' (e.g. co2_emissions, life_expectancy, or any OWID grapher slug).");
        }

        var rawSlug = spec.Slug.Trim().ToLowerInvariant();
        var slug = SlugAliases.TryGetValue(rawSlug, out var aliased) ? aliased : rawSlug;

        if (!SlugRegex.IsMatch(slug))
        {
            return DatasourceResolutionResult.Fail($"Invalid OWID chart slug '{slug}'.");
        }

        List<string>? countryCodes = null;
        if (spec.Countries != null && spec.Countries.Count > 0)
        {
            countryCodes = spec.Countries
                .Select(c => (c ?? string.Empty).Trim().ToUpperInvariant())
                .Where(c => c.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (countryCodes.Count > 8)
            {
                return DatasourceResolutionResult.Fail("owid_chart supports at most 8 countries per chart.");
            }

            foreach (var c in countryCodes)
            {
                if (!CountryRegex.IsMatch(c))
                {
                    return DatasourceResolutionResult.Fail($"Invalid OWID country code '{c}'.");
                }
            }
        }

        var metadataUrl = $"https://ourworldindata.org/grapher/{slug}.metadata.json?v=1&csvType=filtered&useColumnShortNames=true";
        using var metaReq = new HttpRequestMessage(HttpMethod.Get, metadataUrl);
        metaReq.Headers.TryAddWithoutValidation("User-Agent", "SocialWorker/1.0");
        metaReq.Headers.TryAddWithoutValidation("Accept", "application/json");

        var metaResp = await _httpClient.SendAsync(metaReq, ct);
        if (!metaResp.IsSuccessStatusCode)
        {
            return DatasourceResolutionResult.Fail($"OWID metadata request failed for '{slug}' (HTTP {(int)metaResp.StatusCode}).");
        }

        var metaJson = await metaResp.Content.ReadAsStringAsync(ct);
        var metadata = ParseMetadata(metaJson, slug);

        var csvUrl = $"https://ourworldindata.org/grapher/{slug}.csv?v=1&csvType=filtered&useColumnShortNames=true&tab=chart";
        if (countryCodes != null && countryCodes.Count > 0)
        {
            csvUrl += $"&country={Uri.EscapeDataString(string.Join("~", countryCodes))}";
        }

        using var csvReq = new HttpRequestMessage(HttpMethod.Get, csvUrl);
        csvReq.Headers.TryAddWithoutValidation("User-Agent", "SocialWorker/1.0");
        var csvResp = await _httpClient.SendAsync(csvReq, ct);
        if (!csvResp.IsSuccessStatusCode)
        {
            return DatasourceResolutionResult.Fail($"OWID CSV request failed for '{slug}' (HTTP {(int)csvResp.StatusCode}).");
        }

        var csvText = await csvResp.Content.ReadAsStringAsync(ct);
        var lines = csvText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
        {
            return DatasourceResolutionResult.Fail($"No data rows found in OWID chart '{slug}'.");
        }

        var headers = TimeSeriesSampler.ParseCsvLine(lines[0]);
        var metricIdx = ResolveMetricColumnIndex(headers, spec.Column);
        if (metricIdx < 0)
        {
            return DatasourceResolutionResult.Fail($"Could not locate metric column in OWID CSV for '{slug}'.");
        }

        var metricColName = headers[metricIdx];
        var unit = metadata.ColumnUnits.TryGetValue(metricColName, out var u) && !string.IsNullOrWhiteSpace(u)
            ? u
            : metadata.DefaultUnit;

        var rows = new List<(string Entity, string Code, int Year, double Value)>();
        for (var i = 1; i < lines.Length; i++)
        {
            var cols = TimeSeriesSampler.ParseCsvLine(lines[i]);
            if (cols.Count <= metricIdx || cols.Count < 4)
            {
                continue;
            }

            var entity = cols[0].Trim();
            var code = cols[1].Trim().ToUpperInvariant();
            if (!int.TryParse(cols[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            {
                continue;
            }
            if (!double.TryParse(cols[metricIdx].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                !double.IsFinite(value))
            {
                continue;
            }

            if (spec.StartYear.HasValue && year < spec.StartYear.Value)
            {
                continue;
            }
            if (spec.EndYear.HasValue && year > spec.EndYear.Value)
            {
                continue;
            }

            rows.Add((entity, code, year, value));
        }

        if (rows.Count == 0)
        {
            return DatasourceResolutionResult.Fail($"No matching observations found in OWID chart '{slug}'.");
        }

        if (countryCodes == null || countryCodes.Count == 0)
        {
            var selectedNames = metadata.Selection.Take(6).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (selectedNames.Count > 0)
            {
                var filtered = rows.Where(r => selectedNames.Contains(r.Entity)).ToList();
                if (filtered.Count > 0)
                {
                    rows = filtered;
                }
            }
            else
            {
                var topEntities = rows.Select(r => r.Entity).Distinct().Take(6).ToHashSet(StringComparer.Ordinal);
                rows = rows.Where(r => topEntities.Contains(r.Entity)).ToList();
            }
        }

        var byEntity = new Dictionary<string, SortedDictionary<int, double>>(StringComparer.Ordinal);
        foreach (var r in rows)
        {
            if (!byEntity.TryGetValue(r.Entity, out var map))
            {
                map = new SortedDictionary<int, double>();
                byEntity[r.Entity] = map;
            }
            map[r.Year] = Math.Round(r.Value, 2);
        }

        var mode = (spec.Mode ?? "timeseries").Trim().ToLowerInvariant();
        var attribution = string.IsNullOrWhiteSpace(metadata.Citation)
            ? "Our World in Data"
            : $"Our World in Data ({metadata.Citation})";
        var unitPrefix = string.IsNullOrWhiteSpace(unit) ? string.Empty : $"{unit} • ";

        if (mode == "latest_bar")
        {
            var latest = byEntity
                .Where(kvp => kvp.Value.Count > 0)
                .Select(kvp =>
                {
                    var last = kvp.Value.Last();
                    return (Entity: kvp.Key, Year: last.Key, Value: last.Value);
                })
                .OrderByDescending(x => x.Value)
                .ToList();

            var barLabels = latest.Select(x => $"{x.Entity} ({x.Year})").ToList();
            var barValues = latest.Select(x => x.Value).ToList();

            return DatasourceResolutionResult.Ok(new ResolvedChartData(
                "horizontal_bar",
                metadata.Title,
                $"{unitPrefix}Source: {attribution}",
                barLabels,
                new[] { new ChartDataset(metadata.Title, barValues) },
                attribution));
        }

        var allYears = byEntity.Values.SelectMany(d => d.Keys).Distinct().OrderBy(y => y).ToList();
        if (!spec.StartYear.HasValue && !spec.EndYear.HasValue && allYears.Count > 15)
        {
            allYears = allYears.Skip(allYears.Count - 15).ToList();
        }
        if (allYears.Count > 14)
        {
            allYears = TimeSeriesSampler.Downsample(allYears, 14).ToList();
        }

        var labels = allYears.Select(y => y.ToString(CultureInfo.InvariantCulture)).ToList();
        var datasets = new List<ChartDataset>();

        foreach (var kvp in byEntity)
        {
            var series = kvp.Value;
            if (series.Count == 0)
            {
                continue;
            }

            var vals = new List<double>(allYears.Count);
            var lastKnown = series.First().Value;
            foreach (var y in allYears)
            {
                if (series.TryGetValue(y, out var v))
                {
                    lastKnown = v;
                }
                vals.Add(lastKnown);
            }
            datasets.Add(new ChartDataset(kvp.Key, vals));
        }

        return DatasourceResolutionResult.Ok(new ResolvedChartData(
            "line",
            metadata.Title,
            $"{unitPrefix}Source: {attribution}",
            labels,
            datasets,
            attribution));
    }

    private static int ResolveMetricColumnIndex(IReadOnlyList<string> headers, string? requestedColumn)
    {
        if (!string.IsNullOrWhiteSpace(requestedColumn))
        {
            for (var i = 0; i < headers.Count; i++)
            {
                if (string.Equals(headers[i].Trim(), requestedColumn.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }

        for (var i = 3; i < headers.Count; i++)
        {
            if (!string.Equals(headers[i].Trim(), "annotations", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return headers.Count > 3 ? 3 : -1;
    }

    private static (string Title, string Citation, string DefaultUnit, List<string> Selection, Dictionary<string, string> ColumnUnits) ParseMetadata(
        string json,
        string fallbackTitle)
    {
        var title = fallbackTitle;
        var citation = string.Empty;
        var defaultUnit = string.Empty;
        var selection = new List<string>();
        var columnUnits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("chart", out var chartEl))
            {
                if (chartEl.TryGetProperty("title", out var tEl) && !string.IsNullOrWhiteSpace(tEl.GetString()))
                {
                    title = tEl.GetString()!;
                }
                if (chartEl.TryGetProperty("citation", out var cEl) && !string.IsNullOrWhiteSpace(cEl.GetString()))
                {
                    citation = cEl.GetString()!;
                }
                if (chartEl.TryGetProperty("selection", out var sEl) && sEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in sEl.EnumerateArray())
                    {
                        var val = item.GetString();
                        if (!string.IsNullOrWhiteSpace(val))
                        {
                            selection.Add(val);
                        }
                    }
                }
            }

            if (root.TryGetProperty("columns", out var colsEl) && colsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in colsEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.Object &&
                        prop.Value.TryGetProperty("unit", out var unitEl) &&
                        unitEl.ValueKind == JsonValueKind.String)
                    {
                        var u = unitEl.GetString() ?? string.Empty;
                        columnUnits[prop.Name] = u;
                        if (string.IsNullOrEmpty(defaultUnit) && !string.IsNullOrEmpty(u))
                        {
                            defaultUnit = u;
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
        }

        return (title, citation, defaultUnit, selection, columnUnits);
    }
}
