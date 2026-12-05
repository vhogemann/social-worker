using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Models;

namespace SocialWorker.VisualClients.Charts.Datasources.Services;

public sealed class StockPriceDatasourceProvider : IChartDatasourceProvider
{
    private static readonly Regex TickerRegex = new(@"^[A-Za-z0-9.\-\^=]{1,15}$", RegexOptions.Compiled);
    private static readonly Regex UsEquityRegex = new(@"^[A-Z]{1,6}$", RegexOptions.Compiled);
    private static readonly HashSet<string> ValidRanges = new(StringComparer.OrdinalIgnoreCase)
    {
        "1mo", "3mo", "6mo", "1y", "2y", "5y", "ytd"
    };

    private const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly HttpClient _httpClient;

    public StockPriceDatasourceProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "stock_price";

    public TimeSpan CacheTtl => TimeSpan.FromMinutes(10);

    public DatasourceDescriptor Descriptor { get; } = new(
        Id: "stock_price",
        Name: "Stock & Index Prices",
        Description: "Historical equity, ETF, or index closing prices via Yahoo Finance (with NASDAQ fallback for US equities). Supports multi-ticker % change comparison.",
        DefaultChartType: "line",
        Parameters: new[] { "ticker", "tickers", "range (1mo|3mo|6mo|1y|2y|5y|ytd)", "normalize" },
        Aliases: new Dictionary<string, string>(),
        ExamplePayload: new
        {
            datasource = "stock_price",
            ticker = "NVDA",
            range = "6mo"
        });

    public async Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
    {
        var rawTickers = new List<string>();
        if (spec.Tickers != null)
        {
            rawTickers.AddRange(spec.Tickers);
        }
        if (!string.IsNullOrWhiteSpace(spec.Ticker))
        {
            rawTickers.Add(spec.Ticker);
        }

        var tickers = rawTickers
            .Select(t => (t ?? string.Empty).Trim().ToUpperInvariant())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (tickers.Count == 0)
        {
            return DatasourceResolutionResult.Fail("stock_price requires 'ticker' or 'tickers'.");
        }

        if (tickers.Count > 5)
        {
            return DatasourceResolutionResult.Fail("stock_price supports at most 5 tickers per chart.");
        }

        foreach (var t in tickers)
        {
            if (!TickerRegex.IsMatch(t))
            {
                return DatasourceResolutionResult.Fail($"Invalid stock ticker '{t}'.");
            }
        }

        var range = string.IsNullOrWhiteSpace(spec.Range) ? "6mo" : spec.Range.Trim().ToLowerInvariant();
        if (!ValidRanges.Contains(range))
        {
            return DatasourceResolutionResult.Fail($"Invalid range '{range}'. Supported: 1mo, 3mo, 6mo, 1y, 2y, 5y, ytd.");
        }

        var fetched = new List<(string Symbol, string Currency, string Source, List<(DateOnly Date, double Close)> Points)>();
        foreach (var ticker in tickers)
        {
            var single = await FetchTickerAsync(ticker, range, ct);
            if (!single.Success)
            {
                return DatasourceResolutionResult.Fail(single.Error!);
            }
            fetched.Add(single.Series!.Value);
        }

        var normalize = spec.Normalize ?? (tickers.Count > 1);
        var sources = string.Join(" / ", fetched.Select(f => f.Source).Distinct(StringComparer.Ordinal));

        if (fetched.Count == 1)
        {
            var s = fetched[0];
            var sampled = TimeSeriesSampler.Downsample(s.Points, 14);
            var spanDays = sampled.Count >= 2 ? sampled[^1].Date.DayNumber - sampled[0].Date.DayNumber : 90;
            var labels = sampled.Select(p => TimeSeriesSampler.FormatDateLabel(p.Date, spanDays)).ToList();
            var rawValues = sampled.Select(p => Math.Round(p.Close, 2)).ToList();
            var values = normalize ? TimeSeriesSampler.NormalizeToPercentChange(rawValues) : rawValues;
            var unit = normalize ? "% Change" : s.Currency;
            var dsLabel = normalize ? $"{s.Symbol} (%)" : s.Symbol;

            var title = $"{s.Symbol} Stock Price ({range.ToUpperInvariant()})";
            var subtitle = $"{unit} • Source: {sources}";

            return DatasourceResolutionResult.Ok(new ResolvedChartData(
                "line",
                title,
                subtitle,
                labels,
                new[] { new ChartDataset(dsLabel, values) },
                sources));
        }

        var commonDates = fetched[0].Points.Select(p => p.Date).ToHashSet();
        for (var i = 1; i < fetched.Count; i++)
        {
            commonDates.IntersectWith(fetched[i].Points.Select(p => p.Date));
        }

        List<DateOnly> alignedDates;
        if (commonDates.Count >= 2)
        {
            alignedDates = commonDates.OrderBy(d => d).ToList();
        }
        else
        {
            var union = fetched
                .SelectMany(f => f.Points.Select(p => p.Date))
                .Distinct()
                .OrderBy(d => d)
                .ToList();

            if (union.Count < 2)
            {
                return DatasourceResolutionResult.Fail("Insufficient overlapping historical data points for the requested tickers.");
            }
            alignedDates = union;
        }

        var sampledDates = TimeSeriesSampler.Downsample(alignedDates, 14);
        var multiSpanDays = sampledDates.Count >= 2 ? sampledDates[^1].DayNumber - sampledDates[0].DayNumber : 180;
        var multiLabels = sampledDates.Select(d => TimeSeriesSampler.FormatDateLabel(d, multiSpanDays)).ToList();

        var datasets = new List<ChartDataset>();
        foreach (var item in fetched)
        {
            var map = item.Points.ToDictionary(p => p.Date, p => p.Close);
            var alignedValues = new List<double>(sampledDates.Count);
            var lastKnown = item.Points[0].Close;

            foreach (var d in sampledDates)
            {
                if (map.TryGetValue(d, out var val))
                {
                    lastKnown = val;
                    alignedValues.Add(Math.Round(val, 2));
                }
                else
                {
                    var prior = item.Points.LastOrDefault(p => p.Date <= d);
                    var carried = prior.Date != default ? prior.Close : lastKnown;
                    lastKnown = carried;
                    alignedValues.Add(Math.Round(carried, 2));
                }
            }

            var finalValues = normalize ? TimeSeriesSampler.NormalizeToPercentChange(alignedValues) : alignedValues;
            datasets.Add(new ChartDataset(item.Symbol, finalValues));
        }

        var tickerSummary = string.Join(" vs ", fetched.Select(f => f.Symbol));
        var multiTitle = $"{tickerSummary} ({range.ToUpperInvariant()})";
        var multiSubtitle = normalize
            ? $"% Change from Period Start • Source: {sources}"
            : $"{fetched[0].Currency} • Source: {sources}";

        return DatasourceResolutionResult.Ok(new ResolvedChartData(
            "line",
            multiTitle,
            multiSubtitle,
            multiLabels,
            datasets,
            sources));
    }

    private async Task<(bool Success, (string Symbol, string Currency, string Source, List<(DateOnly Date, double Close)> Points)? Series, string? Error)> FetchTickerAsync(
        string ticker,
        string range,
        CancellationToken ct)
    {
        var interval = range switch
        {
            "5y" => "1mo",
            "1y" or "2y" => "1wk",
            _ => "1d"
        };

        var yahooUrl = $"https://query2.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(ticker)}?range={range}&interval={interval}";
        using var yahooReq = new HttpRequestMessage(HttpMethod.Get, yahooUrl);
        yahooReq.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        yahooReq.Headers.TryAddWithoutValidation("Accept", "application/json");

        var yahooResp = await _httpClient.SendAsync(yahooReq, ct);
        if (yahooResp.IsSuccessStatusCode)
        {
            var body = await yahooResp.Content.ReadAsStringAsync(ct);
            var parsed = ParseYahooChartResponse(ticker, body);
            if (parsed != null && parsed.Value.Points.Count > 0)
            {
                return (true, parsed.Value, null);
            }
            return (false, null, $"No historical price data found for ticker '{ticker}'.");
        }

        if ((yahooResp.StatusCode == HttpStatusCode.TooManyRequests || (int)yahooResp.StatusCode >= 500) &&
            UsEquityRegex.IsMatch(ticker))
        {
            var fallback = await FetchNasdaqFallbackAsync(ticker, range, ct);
            if (fallback.Success)
            {
                return fallback;
            }
        }

        return (false, null, $"Failed to fetch stock data for '{ticker}' (HTTP {(int)yahooResp.StatusCode}).");
    }

    private static (string Symbol, string Currency, string Source, List<(DateOnly Date, double Close)> Points)? ParseYahooChartResponse(
        string fallbackSymbol,
        string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("chart", out var chartEl) ||
            !chartEl.TryGetProperty("result", out var resultsEl) ||
            resultsEl.ValueKind != JsonValueKind.Array ||
            resultsEl.GetArrayLength() == 0)
        {
            return null;
        }

        var result = resultsEl[0];
        var meta = result.TryGetProperty("meta", out var metaEl) ? metaEl : default;
        var symbol = meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("symbol", out var symEl)
            ? (symEl.GetString() ?? fallbackSymbol)
            : fallbackSymbol;
        var currency = meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("currency", out var curEl)
            ? (curEl.GetString() ?? "USD")
            : "USD";

        if (!result.TryGetProperty("timestamp", out var tsEl) ||
            tsEl.ValueKind != JsonValueKind.Array ||
            !result.TryGetProperty("indicators", out var indEl) ||
            !indEl.TryGetProperty("quote", out var quoteArr) ||
            quoteArr.ValueKind != JsonValueKind.Array ||
            quoteArr.GetArrayLength() == 0 ||
            !quoteArr[0].TryGetProperty("close", out var closeEl) ||
            closeEl.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var count = Math.Min(tsEl.GetArrayLength(), closeEl.GetArrayLength());
        var byDate = new SortedDictionary<DateOnly, double>();

        for (var i = 0; i < count; i++)
        {
            var tsItem = tsEl[i];
            var closeItem = closeEl[i];
            if (tsItem.ValueKind != JsonValueKind.Number || closeItem.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            var unix = tsItem.GetInt64();
            var price = closeItem.GetDouble();
            if (!double.IsFinite(price))
            {
                continue;
            }

            var date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime);
            byDate[date] = price;
        }

        var points = byDate.Select(kvp => (kvp.Key, kvp.Value)).ToList();
        return (symbol, currency, "Yahoo Finance", points);
    }

    private async Task<(bool Success, (string Symbol, string Currency, string Source, List<(DateOnly Date, double Close)> Points)? Series, string? Error)> FetchNasdaqFallbackAsync(
        string ticker,
        string range,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startDate = TimeSeriesSampler.ResolveRangeStart(range, today);
        var url = $"https://api.nasdaq.com/api/quote/{Uri.EscapeDataString(ticker)}/historical?assetclass=stocks&fromdate={startDate:yyyy-MM-dd}&limit=500";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
        req.Headers.TryAddWithoutValidation("Origin", "https://www.nasdaq.com");
        req.Headers.TryAddWithoutValidation("Referer", "https://www.nasdaq.com/");

        var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return (false, null, $"NASDAQ fallback failed with HTTP {(int)resp.StatusCode}.");
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("data", out var dataEl) ||
            dataEl.ValueKind != JsonValueKind.Object ||
            !dataEl.TryGetProperty("tradesTable", out var tableEl) ||
            !tableEl.TryGetProperty("rows", out var rowsEl) ||
            rowsEl.ValueKind != JsonValueKind.Array)
        {
            return (false, null, $"No historical trades found on NASDAQ for '{ticker}'.");
        }

        var byDate = new SortedDictionary<DateOnly, double>();
        foreach (var row in rowsEl.EnumerateArray())
        {
            if (!row.TryGetProperty("date", out var dProp) || !row.TryGetProperty("close", out var cProp))
            {
                continue;
            }

            var dateText = dProp.GetString();
            var closeText = cProp.GetString()?.Replace("$", string.Empty).Replace(",", string.Empty).Trim();

            if (!DateOnly.TryParseExact(dateText, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                continue;
            }

            if (!double.TryParse(closeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var price))
            {
                continue;
            }

            byDate[date] = price;
        }

        var points = byDate.Select(kvp => (kvp.Key, kvp.Value)).ToList();
        if (points.Count == 0)
        {
            return (false, null, $"No historical price points returned for '{ticker}'.");
        }

        return (true, (ticker, "USD", "NASDAQ", points), null);
    }
}
