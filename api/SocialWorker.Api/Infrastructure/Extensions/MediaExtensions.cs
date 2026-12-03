using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SocialWorker.Api.Features.Charts.Datasources.Services;
using SocialWorker.Api.Features.CodeImages;
using SocialWorker.Api.Features.Media;
using SocialWorker.Api.Features.Media.Services;

namespace SocialWorker.Api.Infrastructure.Extensions;

static partial class ServiceCollectionExtensions
{
    internal static void AddMedia(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<FileStorageProvider>();
        builder.Services.AddScoped<MediaService>();
        builder.Services.AddSingleton<CodeImageRenderer>();
        builder.Services.AddScoped<CodeImageService>();

        builder.Services.AddHttpClient<StockPriceDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        builder.Services.AddHttpClient<FxRateDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        builder.Services.AddHttpClient<WorldBankDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));
        builder.Services.AddHttpClient<OwidChartDatasourceProvider>(client => client.Timeout = TimeSpan.FromSeconds(15));

        builder.Services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<StockPriceDatasourceProvider>());
        builder.Services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<FxRateDatasourceProvider>());
        builder.Services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<WorldBankDatasourceProvider>());
        builder.Services.AddTransient<IChartDatasourceProvider>(sp => sp.GetRequiredService<OwidChartDatasourceProvider>());
        builder.Services.AddScoped<IChartDatasourceOrchestrator, ChartDatasourceOrchestrator>();

        builder.Services.AddScoped<SocialWorker.Api.Features.Charts.Services.ChartService>();
        builder.Services.AddScoped<SocialWorker.Api.Features.Diagrams.Services.DiagramService>();

        builder.Services.AddHttpClient<IImageGenerationClient, OpenRouterImageClient>(client =>
        {
            client.BaseAddress = new Uri("https://openrouter.ai");
            client.Timeout = TimeSpan.FromSeconds(120);
        });

        builder.Services.AddScoped<ImageGenerationService>();
    }
}
