using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Entities;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data;

namespace SocialWorker.VideoApi.Tests;

public sealed class SqliteTestDb : IAsyncDisposable
{
    public SqliteConnection Connection { get; }
    public VideoStudioDbContext Db { get; }

    private SqliteTestDb(SqliteConnection connection, VideoStudioDbContext db)
    {
        Connection = connection;
        Db = db;
    }

    public static async Task<SqliteTestDb> CreateAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<VideoStudioDbContext>()
            .UseSqlite(conn)
            .Options;
        var db = new VideoStudioDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return new SqliteTestDb(conn, db);
    }

    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync();
        await Connection.DisposeAsync();
    }
}

public sealed record EnqueuedTaskRecord(string TaskType, object? Payload, EnqueueTaskOptions? Options);

public sealed class FakeBackgroundTaskQueue : IBackgroundTaskQueue
{
    public List<EnqueuedTaskRecord> Enqueued { get; } = [];

    public Task<Guid> EnqueueAsync<T>(
        string taskType,
        T payload,
        EnqueueTaskOptions? options = null,
        CancellationToken ct = default)
    {
        Enqueued.Add(new EnqueuedTaskRecord(taskType, payload, options));
        return Task.FromResult(Guid.NewGuid());
    }

    public Task<BackgroundTask?> DequeueNextAsync(
        string workerId,
        TimeSpan defaultLease,
        IReadOnlyCollection<string>? allowedTaskTypes = null,
        CancellationToken ct = default)
        => Task.FromResult<BackgroundTask?>(null);

    public Task MarkCompletedAsync(Guid taskId, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task MarkRetryAsync(Guid taskId, string error, TimeSpan retryDelay, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task MarkFailedAsync(Guid taskId, string error, CancellationToken ct = default)
        => Task.CompletedTask;

    public Task<bool> ExtendLeaseAsync(Guid taskId, string workerId, TimeSpan extension, CancellationToken ct = default)
        => Task.FromResult(true);

    public Task<bool> CancelTaskAsync(Guid taskId, CancellationToken ct = default)
        => Task.FromResult(true);

    public Task<bool> RetryTaskAsync(Guid taskId, CancellationToken ct = default)
        => Task.FromResult(true);

    public Task<bool> DeleteTaskAsync(Guid taskId, CancellationToken ct = default)
        => Task.FromResult(true);

    public async IAsyncEnumerable<bool> WaitForWorkSignalAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        yield break;
    }
}

public sealed class FakeTaskExecutionContext : ITaskExecutionContext
{
    public FakeTaskExecutionContext(string taskType = "test", Guid? taskId = null, CancellationToken cancellationToken = default)
    {
        TaskType = taskType;
        TaskId = taskId ?? Guid.NewGuid();
        CancellationToken = cancellationToken;
    }

    public Guid TaskId { get; }
    public string TaskType { get; }
    public int AttemptCount => 1;
    public int MaxAttempts => 3;
    public CancellationToken CancellationToken { get; }
    public int ExtendLockCount { get; private set; }

    public Task<bool> ExtendLockAsync(TimeSpan additionalTime, CancellationToken ct = default)
    {
        ExtendLockCount++;
        return Task.FromResult(true);
    }
}

public sealed class TempVideoWorkspace : IDisposable
{
    public string Root { get; }
    public string VideosRoot { get; }
    public string TranscriptsRoot { get; }

    public TempVideoWorkspace()
    {
        Root = Path.Combine(Path.GetTempPath(), $"video-studio-tests-{Guid.NewGuid():N}");
        VideosRoot = Path.Combine(Root, "videos");
        TranscriptsRoot = Path.Combine(Root, "transcripts");
        Directory.CreateDirectory(VideosRoot);
        Directory.CreateDirectory(TranscriptsRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch
        {
        }
    }
}
