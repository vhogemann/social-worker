using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;

namespace SocialWorker.BackgroundTasks.Extensions;

public sealed class BackgroundTasksBuilder
{
    private readonly IServiceCollection _services;
    private readonly TaskHandlerResolver _resolver = new();
    private readonly List<WorkerOptions> _defaultWorkers = new();

    internal BackgroundTasksBuilder(IServiceCollection services)
    {
        _services = services;
    }

    public BackgroundTasksBuilder AddHandler<THandler>(string taskType, TimeSpan? defaultLease = null)
        where THandler : class, IBackgroundTaskHandler
    {
        _services.AddScoped<THandler>();
        _resolver.Register<THandler>(taskType, defaultLease);
        return this;
    }

    public BackgroundTasksBuilder AddDefaultWorker(string name, params string[] allowedTaskTypes)
    {
        _defaultWorkers.Add(new WorkerOptions
        {
            Name = name,
            AllowedTaskTypes = new List<string>(allowedTaskTypes)
        });
        return this;
    }

    internal ITaskHandlerResolver BuildResolver() => _resolver;
    internal BackgroundTasksHostOptions BuildHostOptions() => new() { DefaultWorkers = _defaultWorkers };
}
