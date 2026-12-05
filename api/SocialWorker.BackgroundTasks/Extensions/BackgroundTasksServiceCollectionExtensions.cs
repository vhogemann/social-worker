using System;
using Microsoft.Extensions.DependencyInjection;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Services;

namespace SocialWorker.BackgroundTasks.Extensions;

public static class BackgroundTasksServiceCollectionExtensions
{
    public static IServiceCollection AddPostgresBackgroundTasks<TDbContext>(
        this IServiceCollection services,
        Action<BackgroundTasksBuilder> configure)
        where TDbContext : class, IBackgroundTaskDbContext
    {
        var builder = new BackgroundTasksBuilder(services);
        configure(builder);

        services.AddScoped<IBackgroundTaskDbContext>(sp => sp.GetRequiredService<TDbContext>());
        services.AddSingleton<IBackgroundTaskQueue, PostgresBackgroundTaskQueue>();
        services.AddSingleton(builder.BuildResolver());
        services.AddSingleton(builder.BuildHostOptions());
        services.AddHostedService<BackgroundTaskHostedService>();

        return services;
    }
}
