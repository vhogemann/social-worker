using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SocialWorker.VisualClients.Charts.Datasources.Models;

namespace SocialWorker.VisualClients.Charts.Datasources.Services;

public sealed class ChartDatasourceOrchestrator : IChartDatasourceOrchestrator
{
    private readonly IReadOnlyDictionary<string, IChartDatasourceProvider> _providers;
    private readonly IMemoryCache _cache;
    private readonly ILogger<ChartDatasourceOrchestrator> _logger;

    public ChartDatasourceOrchestrator(
        IEnumerable<IChartDatasourceProvider> providers,
        IMemoryCache cache,
        ILogger<ChartDatasourceOrchestrator> logger)
    {
        _providers = providers.ToDictionary(p => p.Id.Trim().ToLowerInvariant(), p => p, StringComparer.OrdinalIgnoreCase);
        _cache = cache;
        _logger = logger;
    }

    public IReadOnlyList<DatasourceDescriptor> ListDatasources() =>
        _providers.Values
            .OrderBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => p.Descriptor)
            .ToList();

    public async Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
    {
        var id = spec.GetNormalizedDatasourceId();
        if (string.IsNullOrWhiteSpace(id))
        {
            var available = string.Join(", ", _providers.Keys.OrderBy(k => k, StringComparer.Ordinal));
            return DatasourceResolutionResult.Fail($"Datasource name is required. Available datasources: {available}");
        }

        if (!_providers.TryGetValue(id, out var provider))
        {
            var available = string.Join(", ", _providers.Keys.OrderBy(k => k, StringComparer.Ordinal));
            return DatasourceResolutionResult.Fail($"Unknown chart datasource '{id}'. Available datasources: {available}");
        }

        var cacheKey = BuildCacheKey(id, spec);
        if (_cache.TryGetValue<ResolvedChartData>(cacheKey, out var cached) && cached != null)
        {
            return DatasourceResolutionResult.Ok(cached);
        }

        try
        {
            var result = await provider.ResolveAsync(spec, ct);
            if (result.Success && result.Data != null)
            {
                _cache.Set(cacheKey, result.Data, provider.CacheTtl);
            }
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogError("Timed out fetching chart datasource {Datasource}", id);
            return DatasourceResolutionResult.Fail($"Timed out fetching data from datasource '{id}'.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "HTTP error fetching chart datasource {Datasource}", id);
            return DatasourceResolutionResult.Fail($"Failed to fetch data from datasource '{id}': {ex.Message}");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Invalid JSON payload from chart datasource {Datasource}", id);
            return DatasourceResolutionResult.Fail($"Upstream datasource '{id}' returned an unexpected response format.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Unexpected error resolving chart datasource {Datasource}", id);
            return DatasourceResolutionResult.Fail($"Datasource '{id}' failed: {ex.Message}");
        }
    }

    private static string BuildCacheKey(string id, ChartDatasourceSpec spec)
    {
        var normalizedSpec = spec with
        {
            Datasource = id,
            Ticker = spec.Ticker?.Trim().ToUpperInvariant(),
            Tickers = spec.Tickers?.Select(t => t.Trim().ToUpperInvariant()).OrderBy(t => t, StringComparer.Ordinal).ToList(),
            BaseCurrency = spec.BaseCurrency?.Trim().ToUpperInvariant(),
            TargetCurrency = spec.TargetCurrency?.Trim().ToUpperInvariant(),
            TargetCurrencies = spec.TargetCurrencies?.Select(c => c.Trim().ToUpperInvariant()).OrderBy(c => c, StringComparer.Ordinal).ToList(),
            Indicator = spec.Indicator?.Trim().ToLowerInvariant(),
            Slug = spec.Slug?.Trim().ToLowerInvariant(),
            Countries = spec.Countries?.Select(c => c.Trim().ToUpperInvariant()).ToList(),
            Range = spec.Range?.Trim().ToLowerInvariant(),
            Mode = spec.Mode?.Trim().ToLowerInvariant(),
            Column = spec.Column?.Trim().ToLowerInvariant(),
        };

        return $"chart_ds:{JsonSerializer.Serialize(normalizedSpec)}";
    }
}
