using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.Api.Features.Charts.Models;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts.Datasources;

public sealed class ChartDatasourceOrchestratorTests
{
    private sealed class StubProvider : IChartDatasourceProvider
    {
        private readonly Func<ChartDatasourceSpec, Task<DatasourceResolutionResult>> _resolve;

        public int CallCount { get; private set; }
        public string Id { get; }
        public DatasourceDescriptor Descriptor { get; }
        public TimeSpan CacheTtl { get; } = TimeSpan.FromMinutes(10);

        public StubProvider(string id, Func<ChartDatasourceSpec, Task<DatasourceResolutionResult>> resolve)
        {
            Id = id;
            _resolve = resolve;
            Descriptor = new DatasourceDescriptor(
                id,
                id,
                "Stub",
                "line",
                new[] { "ticker" },
                new Dictionary<string, string>(),
                new { datasource = id });
        }

        public async Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
        {
            CallCount++;
            return await _resolve(spec);
        }
    }

    [Fact]
    public async Task ResolveAsync_CachesSuccessAndDoesNotCacheFailures()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var callNumber = 0;
        var provider = new StubProvider("stock_price", _ =>
        {
            callNumber++;
            if (callNumber == 1)
            {
                throw new HttpRequestException("Upstream 503");
            }

            return Task.FromResult(DatasourceResolutionResult.Ok(new ResolvedChartData(
                "line",
                "NVDA",
                "USD",
                new[] { "Jan", "Feb" },
                new[] { new ChartDataset("NVDA", new[] { 100.0, 120.0 }) },
                "Yahoo Finance")));
        });

        var orchestrator = new ChartDatasourceOrchestrator(
            new[] { provider },
            cache,
            NullLogger<ChartDatasourceOrchestrator>.Instance);

        var spec = new ChartDatasourceSpec(Datasource: "stock_price", Ticker: "NVDA");

        var first = await orchestrator.ResolveAsync(spec);
        Assert.False(first.Success);
        Assert.Equal(1, provider.CallCount);

        var second = await orchestrator.ResolveAsync(spec);
        Assert.True(second.Success);
        Assert.Equal(2, provider.CallCount);

        var third = await orchestrator.ResolveAsync(spec);
        Assert.True(third.Success);
        Assert.Equal(2, provider.CallCount);
    }

    [Fact]
    public async Task ResolveAsync_UnknownDatasource_ListsAvailableProviders()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var provider = new StubProvider("fx_rate", _ => Task.FromResult(DatasourceResolutionResult.Fail("unused")));

        var orchestrator = new ChartDatasourceOrchestrator(
            new[] { provider },
            cache,
            NullLogger<ChartDatasourceOrchestrator>.Instance);

        var result = await orchestrator.ResolveAsync(new ChartDatasourceSpec(Datasource: "missing"));

        Assert.False(result.Success);
        Assert.Contains("fx_rate", result.Error);
    }
}
