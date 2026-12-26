using System;
using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Services;
using SocialWorker.VisualClients.MotionEngine;
using SocialWorker.VisualClients.OpenRouter;

namespace SocialWorker.VisualClients.Extensions;

public static class VisualClientsServiceCollectionExtensions
{
    public static IServiceCollection AddImageEngineClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ImageEngineOptions>(configuration.GetSection(ImageEngineOptions.SectionName));

        services.AddHttpClient<IImageEngineClient, ImageEngineClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<ImageEngineOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });

        return services;
    }

    public static IServiceCollection AddChartDatasources(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddHttpClient<StockPriceDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient<FxRateDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient<WorldBankDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient<OwidChartDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));

        services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<StockPriceDatasourceProvider>());
        services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<FxRateDatasourceProvider>());
        services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<WorldBankDatasourceProvider>());
        services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<OwidChartDatasourceProvider>());
        services.AddScoped<IChartDatasourceOrchestrator, ChartDatasourceOrchestrator>();

        return services;
    }

    public static IServiceCollection AddOpenRouterImageClient(this IServiceCollection services)
    {
        services.AddHttpClient<IImageGenerationClient, OpenRouterImageClient>(client =>
        {
            client.BaseAddress = new Uri("https://openrouter.ai");
            client.Timeout = TimeSpan.FromSeconds(120);
        });

        return services;
    }

    public static IServiceCollection AddLinkPreviewFetcher(this IServiceCollection services)
    {
        services.AddHttpClient(LinkPreviewMetadataFetcher.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        })
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
        });

        services.AddScoped<ILinkPreviewMetadataFetcher, LinkPreviewMetadataFetcher>();
        return services;
    }

    public static IServiceCollection AddMotionEngineClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MotionEngineOptions>(configuration.GetSection(MotionEngineOptions.SectionName));

        services.AddHttpClient<IMotionEngineClient, MotionEngineClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<MotionEngineOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(Math.Max(30, options.TimeoutSeconds));
        });

        return services;
    }
}
