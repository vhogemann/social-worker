using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts.Datasources;

public sealed class WorldBankDatasourceProviderTests
{
    private const string SampleData360Json = """
    {
      "count": 6,
      "value": [
        { "OBS_VALUE": "4.12", "INDICATOR": "WB_WDI_FP_CPI_TOTL_ZG", "REF_AREA": "USA", "SEX": "_T", "AGE": "_T", "URBANISATION": "_T", "TIME_PERIOD": "2023" },
        { "OBS_VALUE": "8.00", "INDICATOR": "WB_WDI_FP_CPI_TOTL_ZG", "REF_AREA": "USA", "SEX": "_T", "AGE": "_T", "URBANISATION": "_T", "TIME_PERIOD": "2022" },
        { "OBS_VALUE": "99.9", "INDICATOR": "WB_WDI_FP_CPI_TOTL_ZG", "REF_AREA": "USA", "SEX": "F", "AGE": "_T", "URBANISATION": "_T", "TIME_PERIOD": "2023" },
        { "OBS_VALUE": "4.59", "INDICATOR": "WB_WDI_FP_CPI_TOTL_ZG", "REF_AREA": "BRA", "SEX": "_T", "AGE": "_T", "URBANISATION": "_T", "TIME_PERIOD": "2023" },
        { "OBS_VALUE": "9.28", "INDICATOR": "WB_WDI_FP_CPI_TOTL_ZG", "REF_AREA": "BRA", "SEX": "_T", "AGE": "_T", "URBANISATION": "_T", "TIME_PERIOD": "2022" }
      ]
    }
    """;

    [Fact]
    public async Task ResolveAsync_AliasAndTimeseries_SortsChronologicallyAndFiltersBreakdowns()
    {
        var handler = new MockHttpMessageHandler(req =>
        {
            Assert.Contains("WB_WDI_FP_CPI_TOTL_ZG", req.RequestUri!.Query);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleData360Json, Encoding.UTF8, "application/json")
            };
        });

        var provider = new WorldBankDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "world_bank",
            Indicator: "inflation",
            Countries: new[] { "usa", "bra" },
            StartYear: 2022));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("line", result.Data.DefaultChartType);
        Assert.Equal(new List<string> { "2022", "2023" }, result.Data.Labels);
        Assert.Equal(2, result.Data.Datasets.Count);
        Assert.Equal(new List<double> { 8.00, 4.12 }, result.Data.Datasets[0].Data);
        Assert.Equal(new List<double> { 9.28, 4.59 }, result.Data.Datasets[1].Data);
        Assert.Contains("World Bank", result.Data.DefaultSubtitle);
    }

    [Fact]
    public async Task ResolveAsync_RawWdiCodeAndLatestBarMode_ReturnsHorizontalBarSortedDescending()
    {
        var handler = new MockHttpMessageHandler(req =>
        {
            Assert.Contains("WB_WDI_SL_UEM_TOTL_ZS", req.RequestUri!.Query);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SampleData360Json, Encoding.UTF8, "application/json")
            };
        });

        var provider = new WorldBankDatasourceProvider(new HttpClient(handler));
        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "world_bank",
            Indicator: "SL.UEM.TOTL.ZS",
            Countries: new[] { "USA", "BRA" },
            Mode: "latest_bar"));

        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal("horizontal_bar", result.Data.DefaultChartType);
        Assert.Equal(new List<string> { "BRA (2023)", "USA (2023)" }, result.Data.Labels);
        Assert.Equal(new List<double> { 4.59, 4.12 }, result.Data.Datasets[0].Data);
    }

    [Fact]
    public async Task ResolveAsync_InvalidCountryCode_ReturnsFailureWithoutHttpCall()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var provider = new WorldBankDatasourceProvider(new HttpClient(handler));

        var result = await provider.ResolveAsync(new ChartDatasourceSpec(
            Datasource: "world_bank",
            Indicator: "inflation",
            Countries: new[] { "US" }));

        Assert.False(result.Success);
        Assert.Empty(handler.Requests);
    }
}
