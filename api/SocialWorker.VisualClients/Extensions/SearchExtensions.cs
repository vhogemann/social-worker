using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SocialWorker.VisualClients.Search;

namespace SocialWorker.VisualClients.Extensions;

public static class SearchServiceCollectionExtensions
{
    public static IServiceCollection AddWebSearch(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SearchOptions>(configuration.GetSection(SearchOptions.SectionName));
        services.AddHttpClient<BraveSearchEngine>();
        services.AddHttpClient<SearXngSearchEngine>();
        services.AddScoped<ISearchEngine>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<SearchOptions>>().Value;
            if (string.Equals(opts.Provider, "Brave", StringComparison.OrdinalIgnoreCase))
            {
                return sp.GetRequiredService<BraveSearchEngine>();
            }
            return sp.GetRequiredService<SearXngSearchEngine>();
        });

        return services;
    }
}
