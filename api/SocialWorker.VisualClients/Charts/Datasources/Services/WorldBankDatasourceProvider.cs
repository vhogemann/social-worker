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

public sealed class WorldBankDatasourceProvider : IChartDatasourceProvider
{
    private static readonly Regex CountryRegex = new(@"^[A-Z]{3}$", RegexOptions.Compiled);
    private static readonly Regex RawIndicatorRegex = new(@"^[A-Za-z0-9._]{3,40}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, (string WdiCode, string Label, string Unit)> IndicatorAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["inflation"] = ("FP.CPI.TOTL.ZG", "Inflation (Annual %)", "%"),
            ["gdp"] = ("NY.GDP.MKTP.CD", "GDP (Current US$)", "USD"),
            ["gdp_per_capita"] = ("NY.GDP.PCAP.CD", "GDP per Capita (Current US$)", "USD"),
            ["gdp_growth"] = ("NY.GDP.MKTP.KD.ZG", "GDP Growth (Annual %)", "%"),
            ["unemployment"] = ("SL.UEM.TOTL.ZS", "Unemployment Rate (%)", "%"),
            ["population"] = ("SP.POP.TOTL", "Total Population", "People"),
            ["co2_per_capita"] = ("EN.GHG.CO2.PC.CE.AR5", "CO2 Emissions per Capita", "t CO2e/capita"),
            ["internet_users"] = ("IT.NET.USER.ZS", "Internet Users (% of Population)", "%"),
            ["life_expectancy"] = ("SP.DYN.LE00.IN", "Life Expectancy at Birth", "Years"),
        };

    private readonly HttpClient _httpClient;

    public WorldBankDatasourceProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "world_bank";

    public TimeSpan CacheTtl => TimeSpan.FromMinutes(60);

    public DatasourceDescriptor Descriptor { get; } = new(
        Id: "world_bank",
        Name: "World Bank Development Indicators (Data360)",
        Description: "Global country-level macroeconomic and development indicators (WDI) supporting multi-country time series or latest-year rankings.",
        DefaultChartType: "line",
        Parameters: new[] { "indicator", "countries (ISO3 array, default [USA, BRA, DEU, JPN])", "startYear", "endYear", "mode (timeseries|latest_bar)" },
        Aliases: IndicatorAliases.ToDictionary(k => k.Key, v => $"{v.Value.WdiCode} ({v.Value.Label})"),
        ExamplePayload: new
        {
            datasource = "world_bank",
            indicator = "inflation",
            countries = new[] { "USA", "BRA", "DEU" },
            startYear = 2018
        });

    public async Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(spec.Indicator))
        {
            return DatasourceResolutionResult.Fail("world_bank requires 'indicator' (e.g. inflation, gdp, unemployment, or a WDI code).");
        }

        var rawIndicator = spec.Indicator.Trim();
        string indicatorTitle;
        string unit;
        string data360Id;

        if (IndicatorAliases.TryGetValue(rawIndicator, out var aliasInfo))
        {
            indicatorTitle = aliasInfo.Label;
            unit = aliasInfo.Unit;
            data360Id = ToData360IndicatorId(aliasInfo.WdiCode);
        }
        else if (RawIndicatorRegex.IsMatch(rawIndicator))
        {
            indicatorTitle = rawIndicator.ToUpperInvariant();
            unit = "Value";
            data360Id = ToData360IndicatorId(rawIndicator);
        }
        else
        {
            return DatasourceResolutionResult.Fail($"Invalid World Bank indicator '{rawIndicator}'.");
        }

        var countries = (spec.Countries != null && spec.Countries.Count > 0)
            ? spec.Countries.Select(c => (c ?? string.Empty).Trim().ToUpperInvariant()).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList()
            : new List<string> { "USA", "BRA", "DEU", "JPN" };

        if (countries.Count > 8)
        {
            return DatasourceResolutionResult.Fail("world_bank supports at most 8 countries per chart.");
        }

        foreach (var c in countries)
        {
            if (!CountryRegex.IsMatch(c))
            {
                return DatasourceResolutionResult.Fail($"Invalid ISO3 country code '{c}'. Example: USA, BRA, DEU.");
            }
        }

        var url = $"https://data360api.worldbank.org/data360/data?DATABASE_ID=WB_WDI&INDICATOR={Uri.EscapeDataString(data360Id)}&REF_AREA={Uri.EscapeDataString(string.Join(",", countries))}&top=1000";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "SocialWorker/1.0");
        req.Headers.TryAddWithoutValidation("Accept", "application/json");

        var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return DatasourceResolutionResult.Fail($"World Bank Data360 API failed (HTTP {(int)resp.StatusCode}).");
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("value", out var valueEl) || valueEl.ValueKind != JsonValueKind.Array)
        {
            return DatasourceResolutionResult.Fail("World Bank Data360 API returned unexpected payload.");
        }

        var byCountry = new Dictionary<string, SortedDictionary<int, double>>(StringComparer.Ordinal);
        foreach (var c in countries)
        {
            byCountry[c] = new SortedDictionary<int, double>();
        }

        foreach (var row in valueEl.EnumerateArray())
        {
            if (!IsTotalBreakdown(row, "SEX") ||
                !IsTotalBreakdown(row, "AGE") ||
                !IsTotalBreakdown(row, "URBANISATION"))
            {
                continue;
            }

            if (!row.TryGetProperty("REF_AREA", out var areaProp) ||
                !row.TryGetProperty("TIME_PERIOD", out var periodProp) ||
                !row.TryGetProperty("OBS_VALUE", out var obsProp))
            {
                continue;
            }

            var area = (areaProp.GetString() ?? string.Empty).Trim().ToUpperInvariant();
            if (!byCountry.ContainsKey(area))
            {
                continue;
            }

            if (!TryParseYear(periodProp, out var year) || !TryParseDouble(obsProp, out var val))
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

            byCountry[area][year] = Math.Round(val, 2);
        }

        var mode = (spec.Mode ?? "timeseries").Trim().ToLowerInvariant();
        const string attribution = "World Bank Data360 (WDI)";

        if (mode == "latest_bar")
        {
            var latestRows = countries
                .Where(c => byCountry[c].Count > 0)
                .Select(c =>
                {
                    var last = byCountry[c].Last();
                    return (Country: c, Year: last.Key, Value: last.Value);
                })
                .OrderByDescending(x => x.Value)
                .ToList();

            if (latestRows.Count == 0)
            {
                return DatasourceResolutionResult.Fail("No matching World Bank observations found for the requested indicator and countries.");
            }

            var barLabels = latestRows.Select(r => $"{r.Country} ({r.Year})").ToList();
            var barValues = latestRows.Select(r => r.Value).ToList();

            return DatasourceResolutionResult.Ok(new ResolvedChartData(
                "horizontal_bar",
                indicatorTitle,
                $"Latest Available Year ({unit}) • Source: {attribution}",
                barLabels,
                new[] { new ChartDataset(indicatorTitle, barValues) },
                attribution));
        }

        var allYears = byCountry.Values.SelectMany(d => d.Keys).Distinct().OrderBy(y => y).ToList();
        if (allYears.Count == 0)
        {
            return DatasourceResolutionResult.Fail("No matching World Bank observations found for the requested indicator and countries.");
        }

        if (!spec.StartYear.HasValue && !spec.EndYear.HasValue && allYears.Count > 10)
        {
            allYears = allYears.Skip(allYears.Count - 10).ToList();
        }
        else if (allYears.Count > 14)
        {
            allYears = TimeSeriesSampler.Downsample(allYears, 14).ToList();
        }

        var labels = allYears.Select(y => y.ToString(CultureInfo.InvariantCulture)).ToList();
        var datasets = new List<ChartDataset>();

        foreach (var c in countries)
        {
            var series = byCountry[c];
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

            datasets.Add(new ChartDataset(c, vals));
        }

        var spanSubtitle = $"{unit} ({allYears[0]}–{allYears[^1]}) • Source: {attribution}";
        return DatasourceResolutionResult.Ok(new ResolvedChartData(
            "line",
            indicatorTitle,
            spanSubtitle,
            labels,
            datasets,
            attribution));
    }

    private static string ToData360IndicatorId(string wdiCode)
    {
        var upper = wdiCode.Trim().ToUpperInvariant().Replace('.', '_');
        return upper.StartsWith("WB_WDI_", StringComparison.Ordinal) ? upper : $"WB_WDI_{upper}";
    }

    private static bool IsTotalBreakdown(JsonElement row, string field)
    {
        if (!row.TryGetProperty(field, out var prop) || prop.ValueKind == JsonValueKind.Null)
        {
            return true;
        }
        var val = (prop.GetString() ?? string.Empty).Trim();
        return val.Length == 0 || val == "_T" || val == "_Z";
    }

    private static bool TryParseYear(JsonElement prop, out int year)
    {
        year = 0;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var numYear))
        {
            year = numYear;
            return year is >= 1900 and <= 2100;
        }
        var raw = prop.GetString()?.Trim();
        if (string.IsNullOrEmpty(raw) || raw.Length < 4)
        {
            return false;
        }
        return int.TryParse(raw[..4], NumberStyles.Integer, CultureInfo.InvariantCulture, out year);
    }

    private static bool TryParseDouble(JsonElement prop, out double val)
    {
        val = 0;
        if (prop.ValueKind == JsonValueKind.Number)
        {
            val = prop.GetDouble();
            return double.IsFinite(val);
        }
        if (prop.ValueKind == JsonValueKind.String)
        {
            return double.TryParse(prop.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out val) && double.IsFinite(val);
        }
        return false;
    }
}
