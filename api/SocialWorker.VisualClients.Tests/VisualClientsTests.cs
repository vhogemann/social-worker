using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.VisualClients.Extensions;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.OpenRouter;

namespace SocialWorker.VisualClients.Tests;

public sealed class VisualClientsTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content != null)
            {
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }
            return _responder(request);
        }
    }

    [Fact]
    public void ServiceCollectionExtensions_RegistersAllVisualClientsAndDatasources()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ImageEngine:BaseUrl"] = "http://image-engine:8000",
                ["ImageEngine:TimeoutSeconds"] = "45"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddImageEngineClient(config);
        services.AddChartDatasources();
        services.AddOpenRouterImageClient();

        using var sp = services.BuildServiceProvider();
        Assert.NotNull(sp.GetRequiredService<IImageEngineClient>());
        Assert.NotNull(sp.GetRequiredService<IImageGenerationClient>());

        var orchestrator = sp.GetRequiredService<IChartDatasourceOrchestrator>();
        var datasources = orchestrator.ListDatasources();
        Assert.Equal(4, datasources.Count);
    }

    [Fact]
    public async Task OpenRouterImageClient_ValidatesPromptNormalizesLegacyModelAndDecodesBase64()
    {
        var expectedBytes = Encoding.UTF8.GetBytes("png-binary");
        var handler = new StubHttpMessageHandler(_ =>
        {
            var payload = JsonSerializer.Serialize(new OpenRouterImageResponse(
                new[] { new OpenRouterImageData(Convert.ToBase64String(expectedBytes), null) }));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        });

        var http = new HttpClient(handler) { BaseAddress = new Uri("https://openrouter.ai") };
        var client = new OpenRouterImageClient(http, NullLogger<OpenRouterImageClient>.Instance);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GenerateImageAsync("   "));

        var result = await client.GenerateImageAsync("cyberpunk chart", model: "black-forest-labs/flux-1-schnell", aspectRatio: "16:9", apiKey: "sk-test");
        Assert.Equal(expectedBytes, result);
        Assert.Contains(OpenRouterImageClient.DefaultModel, handler.LastBody);
        Assert.Equal("Bearer", handler.LastRequest!.Headers.Authorization!.Scheme);
    }

    [Fact]
    public void TimeSeriesSampler_DownsamplesWhilePreservingEndpoints()
    {
        var points = new List<(string Label, double Value)>();
        for (var i = 0; i < 40; i++)
        {
            points.Add(($"D{i}", i));
        }

        var sampled = TimeSeriesSampler.Downsample(points, maxPoints: 10);
        Assert.True(sampled.Count <= 10);
        Assert.Equal("D0", sampled[0].Label);
        Assert.Equal("D39", sampled[^1].Label);
    }

    [Fact]
    public async Task ChartDatasourceOrchestrator_ReturnsErrorOnMissingOrUnknownDatasource()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddChartDatasources();
        using var sp = services.BuildServiceProvider();

        var orchestrator = sp.GetRequiredService<IChartDatasourceOrchestrator>();

        var missing = await orchestrator.ResolveAsync(new ChartDatasourceSpec());
        Assert.False(missing.Success);
        Assert.Contains("Datasource name is required", missing.Error);

        var unknown = await orchestrator.ResolveAsync(new ChartDatasourceSpec(Datasource: "does_not_exist"));
        Assert.False(unknown.Success);
        Assert.Contains("Unknown chart datasource", unknown.Error);
    }
}
