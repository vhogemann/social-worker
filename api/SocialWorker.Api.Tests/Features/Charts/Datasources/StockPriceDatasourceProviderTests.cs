using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts.Datasources;

public sealed class StockPriceDatasourceProviderTests
{
    [Fact]
    public async Task ResolveAsync_SingleTicker_ParsesYahooV8AndSetsMetadata()
    {
        var json = """
        {
          "chart": {
            "result": [
              {
                "meta": {
                  "currency": "USD",
                  "symbol": "NVDA",
                  "shortName": "NVIDIA Corporation"
                },
                "timestamp": [1767225600, 1767312000, 1767398400],
                "indicators": {
                  "quote": [
                    {
                      "close": [140.5, null, 152.25]
                    }
                  ]
                }
              }
            ]
          }
        }
        """;

        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        var provider = new StockPriceDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "stock_price",
            Ticker: "nvda",
            Range: "6mo"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("line", result.Data.DefaultChartType);
        Assert.Contains("NVDA", result.Data.DefaultTitle);
        Assert.Contains("USD", result.Data.DefaultSubtitle);
        Assert.Contains("Yahoo Finance", result.Data.DefaultSubtitle);
        Assert.Equal(2, result.Data.Labels.Count);
        Assert.Single(result.Data.Datasets);
        Assert.Equal(new List<double> { 140.5, 152.25 }, result.Data.Datasets[0].Data);
    }

    [Fact]
    public async Task ResolveAsync_MultipleTickers_NormalizesToPercentChangeByDefault()
    {
        var nvdaJson = """
        {
          "chart": {
            "result": [{
              "meta": { "currency": "USD", "symbol": "NVDA" },
              "timestamp": [1767225600, 1767398400, 1767571200],
              "indicators": { "quote": [{ "close": [100.0, 120.0, 150.0] }] }
            }]
          }
        }
        """;

        var amdJson = """
        {
          "chart": {
            "result": [{
              "meta": { "currency": "USD", "symbol": "AMD" },
              "timestamp": [1767225600, 1767398400, 1767571200],
              "indicators": { "quote": [{ "close": [200.0, 180.0, 220.0] }] }
            }]
          }
        }
        """;

        var handler = new MockHttpMessageHandler(req =>
        {
            var body = req.RequestUri!.AbsolutePath.Contains("AMD") ? amdJson : nvdaJson;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        });

        var provider = new StockPriceDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "stock_price",
            Tickers: new[] { "NVDA", "AMD" },
            Range: "1y"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(2, result.Data.Datasets.Count);
        Assert.Contains("% Change", result.Data.DefaultSubtitle);
        Assert.Equal(new List<double> { 0.0, 20.0, 50.0 }, result.Data.Datasets[0].Data);
        Assert.Equal(new List<double> { 0.0, -10.0, 10.0 }, result.Data.Datasets[1].Data);
    }

    [Fact]
    public async Task ResolveAsync_YahooRateLimited_FallsBackToNasdaqForUsTicker()
    {
        var nasdaqJson = """
        {
          "data": {
            "symbol": "NVDA",
            "tradesTable": {
              "rows": [
                { "date": "12/02/2026", "close": "$151.72" },
                { "date": "12/01/2026", "close": "$148.00" }
              ]
            }
          }
        }
        """;

        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.RequestUri!.Host.Contains("yahoo"))
            {
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(nasdaqJson, Encoding.UTF8, "application/json")
            };
        });

        var provider = new StockPriceDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "stock_price",
            Ticker: "NVDA",
            Range: "3mo"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Contains("NASDAQ", result.Data.DefaultSubtitle);
        Assert.Equal(new List<double> { 148.00, 151.72 }, result.Data.Datasets[0].Data);
    }

    [Fact]
    public async Task ResolveAsync_InvalidTicker_ReturnsFailureWithoutHttpCall()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var provider = new StockPriceDatasourceProvider(new HttpClient(handler));

        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "stock_price",
            Ticker: "../etc/passwd"));

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
    }
}
