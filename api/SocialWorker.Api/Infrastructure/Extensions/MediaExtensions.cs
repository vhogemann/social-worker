using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SocialWorker.Api.Features.Charts.Services;
using SocialWorker.Api.Features.CodeImages;
using SocialWorker.Api.Features.Diagrams.Services;
using SocialWorker.Api.Features.Media;
using SocialWorker.Api.Features.Media.Services;
using SocialWorker.VisualClients.Extensions;

namespace SocialWorker.Api.Infrastructure.Extensions;

static partial class ServiceCollectionExtensions
{
    internal static void AddMedia(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<FileStorageProvider>();
        builder.Services.AddScoped<MediaService>();
        builder.Services.AddSingleton<CodeImageRenderer>();
        builder.Services.AddScoped<CodeImageService>();

        builder.Services.AddChartDatasources();
        builder.Services.AddScoped<ChartService>();
        builder.Services.AddScoped<DiagramService>();

        builder.Services.AddOpenRouterImageClient();
        builder.Services.AddScoped<ImageGenerationService>();
    }
}
