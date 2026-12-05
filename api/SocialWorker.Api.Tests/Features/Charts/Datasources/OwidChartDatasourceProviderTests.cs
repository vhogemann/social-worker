using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts.Datasources;

public sealed class OwidChartDatasourceProviderTests
{
    private const string MetadataJson = """
    {
      "chart": {
        "title": "Annual CO2 emissions",
        "citation": "Global Carbon Budget (2026)",
        "selection": ["United States", "Brazil"]
      },
      "columns": {
        "emissions_total": {
          "titleShort": "Annual CO2 emissions",
          "unit": "tonnes"
        }
      }
    }
    """;

    private const string CsvData = """
    entity,code,year,emissions_total
    United States,USA,2020,4700000000
    United States,USA,2022,5050000000
    Brazil,BRA,2020,450000000
    Brazil,BRA,2022,480000000
    """;

    [Fact]
    public async Task ResolveAsync_AliasAndTimeseries_ParsesMetadataAndCsv()
    {
        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith(".metadata.json"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(MetadataJson, Encoding.UTF8, "application/json")
                };
            }

            Assert.Contains("annual-co2-emissions-per-country.csv", req.RequestUri.AbsolutePath);
            Assert.Contains("country=USA~BRA", req.RequestUri.Query);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CsvData, Encoding.UTF8, "text/csv")
            };
        });

        var provider = new OwidChartDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "owid_chart",
            Slug: "co2_emissions",
            Countries: new[] { "USA", "BRA" },
            StartYear: 2020));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("line", result.Data.DefaultChartType);
        Assert.Equal("Annual CO2 emissions", result.Data.DefaultTitle);
        Assert.Contains("Our World in Data", result.Data.DefaultSubtitle);
        Assert.Equal(new List<string> { "2020", "2022" }, result.Data.Labels);
        Assert.Equal(2, result.Data.Datasets.Count);
    }

    [Fact]
    public async Task ResolveAsync_LatestBarMode_ReturnsSortedHorizontalBar()
    {
        var handler = new MockHttpMessageHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith(".metadata.json"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(MetadataJson, Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(CsvData, Encoding.UTF8, "text/csv")
            };
        });

        var provider = new OwidChartDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "owid_chart",
            Slug: "annual-co2-emissions-per-country",
            Countries: new[] { "USA", "BRA" },
            Mode: "latest_bar"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("horizontal_bar", result.Data.DefaultChartType);
        Assert.Equal(new List<string> { "United States (2022)", "Brazil (2022)" }, result.Data.Labels);
        Assert.Equal(new List<double> { 5050000000, 480000000 }, result.Data.Datasets[0].Data);
    }

    [Fact]
    public async Task ResolveAsync_InvalidSlugTraversal_ReturnsFailureWithoutHttpCall()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var provider = new OwidChartDatasourceProvider(new HttpClient(handler));

        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "owid_chart",
            Slug: "../secrets"));

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
    }
}
