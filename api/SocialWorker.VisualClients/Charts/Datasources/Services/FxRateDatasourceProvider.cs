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

public sealed class FxRateDatasourceProvider : IChartDatasourceProvider
{
    private static readonly Regex CurrencyRegex = new(@"^[A-Z]{3}$", RegexOptions.Compiled);
    private static readonly HashSet<string> ValidRanges = new(StringComparer.OrdinalIgnoreCase)
    {
        "1mo", "3mo", "6mo", "1y", "2y", "5y", "ytd"
    };

    private readonly HttpClient _httpClient;

    public FxRateDatasourceProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "fx_rate";

    public TimeSpan CacheTtl => TimeSpan.FromMinutes(10);

    public DatasourceDescriptor Descriptor { get; } = new(
        Id: "fx_rate",
        Name: "Foreign Exchange Rates (ECB)",
        Description: "Official European Central Bank reference exchange rates via Frankfurter. Supports single currency pairs and multi-currency % comparisons.",
        DefaultChartType: "line",
        Parameters: new[] { "base (ISO3, default USD)", "target", "targets", "range (1mo|3mo|6mo|1y|2y|5y|ytd)", "normalize" },
        Aliases: new Dictionary<string, string>(),
        ExamplePayload: new
        {
            datasource = "fx_rate",
            @base = "USD",
            target = "BRL",
            range = "1y"
        });

    public async Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
    {
        var baseCurrency = string.IsNullOrWhiteSpace(spec.BaseCurrency)
            ? "USD"
            : spec.BaseCurrency.Trim().ToUpperInvariant();

        if (!CurrencyRegex.IsMatch(baseCurrency))
        {
            return DatasourceResolutionResult.Fail($"Invalid base currency '{baseCurrency}'. Expected 3-letter ISO code (e.g. USD, EUR).");
        }

        var rawTargets = new List<string>();
        if (spec.TargetCurrencies != null)
        {
            rawTargets.AddRange(spec.TargetCurrencies);
        }
        if (!string.IsNullOrWhiteSpace(spec.TargetCurrency))
        {
            rawTargets.Add(spec.TargetCurrency);
        }

        var targets = rawTargets
            .Select(c => (c ?? string.Empty).Trim().ToUpperInvariant())
            .Where(c => c.Length > 0 && c != baseCurrency)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (targets.Count == 0)
        {
            return DatasourceResolutionResult.Fail("fx_rate requires 'target' or 'targets' distinct from 'base'.");
        }

        if (targets.Count > 5)
        {
            return DatasourceResolutionResult.Fail("fx_rate supports at most 5 target currencies.");
        }

        foreach (var target in targets)
        {
            if (!CurrencyRegex.IsMatch(target))
            {
                return DatasourceResolutionResult.Fail($"Invalid target currency '{target}'. Expected 3-letter ISO code (e.g. BRL, EUR).");
            }
        }

        var range = string.IsNullOrWhiteSpace(spec.Range) ? "6mo" : spec.Range.Trim().ToLowerInvariant();
        if (!ValidRanges.Contains(range))
        {
            return DatasourceResolutionResult.Fail($"Invalid range '{range}'. Supported: 1mo, 3mo, 6mo, 1y, 2y, 5y, ytd.");
        }

        var endDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var startDate = TimeSeriesSampler.ResolveRangeStart(range, endDate);
        var url = $"https://api.frankfurter.dev/v1/{startDate:yyyy-MM-dd}..{endDate:yyyy-MM-dd}?from={baseCurrency}&to={string.Join(",", targets)}";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "SocialWorker/1.0");
        req.Headers.TryAddWithoutValidation("Accept", "application/json");

        var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return DatasourceResolutionResult.Fail($"Frankfurter FX API failed (HTTP {(int)resp.StatusCode}).");
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("rates", out var ratesEl) || ratesEl.ValueKind != JsonValueKind.Object)
        {
            return DatasourceResolutionResult.Fail("Frankfurter FX API returned no rates.");
        }

        var rows = new SortedDictionary<DateOnly, Dictionary<string, double>>();
        foreach (var prop in ratesEl.EnumerateObject())
        {
            if (!DateOnly.TryParseExact(prop.Name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                prop.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var rateProp in prop.Value.EnumerateObject())
            {
                if (rateProp.Value.ValueKind == JsonValueKind.Number)
                {
                    map[rateProp.Name.ToUpperInvariant()] = rateProp.Value.GetDouble();
                }
            }
            rows[date] = map;
        }

        if (rows.Count == 0)
        {
            return DatasourceResolutionResult.Fail("No exchange rate observations returned for the requested period.");
        }

        var sortedEntries = rows.ToList();
        var sampledEntries = TimeSeriesSampler.Downsample(sortedEntries, 14);
        var spanDays = sampledEntries.Count >= 2 ? sampledEntries[^1].Key.DayNumber - sampledEntries[0].Key.DayNumber : 90;
        var labels = sampledEntries.Select(e => TimeSeriesSampler.FormatDateLabel(e.Key, spanDays)).ToList();

        var normalize = spec.Normalize ?? (targets.Count > 1);
        var datasets = new List<ChartDataset>();

        foreach (var target in targets)
        {
            var raw = new List<double>(sampledEntries.Count);
            var lastVal = 0.0;
            foreach (var entry in sampledEntries)
            {
                if (entry.Value.TryGetValue(target, out var v))
                {
                    lastVal = v;
                }
                raw.Add(Math.Round(lastVal, 4));
            }

            var finalVals = normalize ? TimeSeriesSampler.NormalizeToPercentChange(raw) : raw;
            var seriesLabel = targets.Count == 1
                ? (normalize ? $"{baseCurrency}/{target} (%)" : $"{baseCurrency}/{target}")
                : target;
            datasets.Add(new ChartDataset(seriesLabel, finalVals));
        }

        const string attribution = "Frankfurter (ECB)";
        var title = targets.Count == 1
            ? $"{baseCurrency} to {targets[0]} Exchange Rate ({range.ToUpperInvariant()})"
            : $"{baseCurrency} Exchange Rates ({range.ToUpperInvariant()})";
        var subtitle = normalize
            ? $"% Change vs {baseCurrency} • Source: {attribution}"
            : targets.Count == 1
                ? $"1 {baseCurrency} in {targets[0]} • Source: {attribution}"
                : $"Rates per 1 {baseCurrency} • Source: {attribution}";

        return DatasourceResolutionResult.Ok(new ResolvedChartData(
            "line",
            title,
            subtitle,
            labels,
            datasets,
            attribution));
    }
}
