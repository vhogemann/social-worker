using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts.Datasources;

public sealed class FxRateDatasourceProviderTests
{
    [Fact]
    public async Task ResolveAsync_SingleTarget_ParsesFrankfurterRates()
    {
        var json = """
        {
          "amount": 1.0,
          "base": "USD",
          "rates": {
            "2026-06-01": { "BRL": 5.02 },
            "2026-06-03": { "BRL": 5.14 },
            "2026-06-02": { "BRL": 5.05 }
          }
        }
        """;

        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        var provider = new FxRateDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "fx_rate",
            BaseCurrency: "usd",
            TargetCurrency: "brl",
            Range: "6mo"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("line", result.Data.DefaultChartType);
        Assert.Contains("USD to BRL", result.Data.DefaultTitle);
        Assert.Contains("Frankfurter (ECB)", result.Data.DefaultSubtitle);
        Assert.Equal(new List<double> { 5.02, 5.05, 5.14 }, result.Data.Datasets[0].Data);
    }

    [Fact]
    public async Task ResolveAsync_MultipleTargets_NormalizesToPercentChangeByDefault()
    {
        var json = """
        {
          "amount": 1.0,
          "base": "USD",
          "rates": {
            "2026-06-01": { "EUR": 0.80, "BRL": 5.00 },
            "2026-06-02": { "EUR": 0.88, "BRL": 4.50 }
          }
        }
        """;

        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        var provider = new FxRateDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "fx_rate",
            BaseCurrency: "USD",
            TargetCurrencies: new[] { "EUR", "BRL" },
            Range: "3mo"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data.Datasets.Count);
        Assert.Contains("% Change", result.Data.DefaultSubtitle);
        Assert.Equal(new List<double> { 0.0, 10.0 }, result.Data.Datasets[0].Data);
        Assert.Equal(new List<double> { 0.0, -10.0 }, result.Data.Datasets[1].Data);
    }

    [Fact]
    public async Task ResolveAsync_InvalidCurrency_ReturnsFailureWithoutHttpCall()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var provider = new FxRateDatasourceProvider(new HttpClient(handler));

        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "fx_rate",
            BaseCurrency: "INVALID",
            TargetCurrency: "BRL"));

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
    }
}
