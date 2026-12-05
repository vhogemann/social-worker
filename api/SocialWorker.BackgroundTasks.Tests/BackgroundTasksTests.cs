using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Data;
using SocialWorker.BackgroundTasks.Entities;
using SocialWorker.BackgroundTasks.Extensions;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.BackgroundTasks.Services;

namespace SocialWorker.BackgroundTasks.Tests;

public sealed class BackgroundTasksTests : IDisposable
{
    private sealed class TestDbContext : DbContext, IBackgroundTaskDbContext
    {
        public DbSet<BackgroundTask> BackgroundTasks => Set<BackgroundTask>();

        public TestDbContext(DbContextOptions<TestDbContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ConfigureBackgroundTasks();
        }
    }

    private sealed record SamplePayload(string Value);

    private sealed class SampleHandler : BackgroundTaskHandlerBase<SamplePayload>
    {
        public override string TaskType => "sample-job";
        public override TimeSpan DefaultLeaseTimeout => TimeSpan.FromMinutes(12);

        public override Task<TaskResult> ExecuteAsync(SamplePayload payload, ITaskExecutionContext context, CancellationToken ct)
            => Task.FromResult(TaskResult.Success());
    }

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TestDbContext> _dbOptions;

    public BackgroundTasksTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(_connection)
            .Options;

        using var db = new TestDbContext(_dbOptions);
        db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped(_ => new TestDbContext(_dbOptions));
        services.AddPostgresBackgroundTasks<TestDbContext>(tasks =>
        {
            tasks.AddHandler<SampleHandler>("sample-job", TimeSpan.FromMinutes(12));
            tasks.AddDefaultWorker("worker-sample", "sample-job");
        });
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddPostgresBackgroundTasks_RegistersQueueResolverHandlersAndHostedService()
    {
        using var sp = BuildProvider();

        Assert.IsType<PostgresBackgroundTaskQueue>(sp.GetRequiredService<IBackgroundTaskQueue>());
        var resolver = sp.GetRequiredService<ITaskHandlerResolver>();
        Assert.Equal(TimeSpan.FromMinutes(12), resolver.GetDefaultLeaseTimeout("sample-job"));

        using var scope = sp.CreateScope();
        var handler = resolver.ResolveHandler(scope.ServiceProvider, "sample-job");
        Assert.IsType<SampleHandler>(handler);

        var hostOptions = sp.GetRequiredService<BackgroundTasksHostOptions>();
        Assert.Single(hostOptions.DefaultWorkers);
        Assert.Equal("worker-sample", hostOptions.DefaultWorkers[0].Name);

        var hostedServices = sp.GetServices<IHostedService>();
        Assert.Contains(hostedServices, s => s is BackgroundTaskHostedService);
    }

    [Fact]
    public async Task Queue_EnqueueDeduplicatesAndFiltersByAllowedTaskTypes()
    {
        using var sp = BuildProvider();
        var queue = sp.GetRequiredService<IBackgroundTaskQueue>();

        var opts = EnqueueTaskOptions.WithDeduplication("dup-1");
        var id1 = await queue.EnqueueAsync("sample-job", new SamplePayload("a"), opts);
        var id2 = await queue.EnqueueAsync("sample-job", new SamplePayload("b"), opts);
        var otherId = await queue.EnqueueAsync("other-job", new SamplePayload("c"));

        Assert.Equal(id1, id2);
        Assert.NotEqual(id1, otherId);

        var wrongFilter = await queue.DequeueNextAsync("w1", TimeSpan.FromMinutes(5), new[] { "unrelated-job" });
        Assert.Null(wrongFilter);

        var claimed = await queue.DequeueNextAsync("w1", TimeSpan.FromMinutes(5), new[] { "sample-job" });
        Assert.NotNull(claimed);
        Assert.Equal(id1, claimed!.Id);
        Assert.Equal(BackgroundTaskStatus.Running, claimed.Status);

        Assert.True(await queue.ExtendLeaseAsync(id1, "w1", TimeSpan.FromMinutes(10)));
        Assert.False(await queue.ExtendLeaseAsync(id1, "w2", TimeSpan.FromMinutes(10)));

        await queue.MarkRetryAsync(id1, "transient", TimeSpan.Zero);
        var retried = await queue.DequeueNextAsync("w1", TimeSpan.FromMinutes(5), new[] { "sample-job" });
        Assert.NotNull(retried);
        Assert.Equal(2, retried!.AttemptCount);

        await queue.MarkCompletedAsync(id1);
        Assert.True(await queue.CancelTaskAsync(otherId));
        Assert.True(await queue.RetryTaskAsync(otherId));
        Assert.True(await queue.DeleteTaskAsync(otherId));
    }
}
