using SocialWorker.VisualClients.Extensions;

namespace SocialWorker.Api.Infrastructure.Extensions;

static partial class ServiceCollectionExtensions
{
    internal static void AddSearch(this IHostApplicationBuilder builder)
        => builder.Services.AddWebSearch(builder.Configuration);
}
