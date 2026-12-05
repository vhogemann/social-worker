using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SocialWorker.Api.Features.Templates.Services;
using SocialWorker.VisualClients.Extensions;

namespace SocialWorker.Api.Infrastructure.Extensions;

static partial class ServiceCollectionExtensions
{
    internal static void AddImageEngine(this IHostApplicationBuilder builder)
    {
        builder.Services.AddImageEngineClient(builder.Configuration);
        builder.Services.AddScoped<TemplateGeneratorService>();
    }
}
