namespace SocialWorker.VideoApi.Features.Uploads;

public sealed class UploadStaleSessionCleanupService : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<UploadStaleSessionCleanupService> _logger;

    public UploadStaleSessionCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<UploadStaleSessionCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CleanupInterval);
        await RunCleanupOnceAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunCleanupOnceAsync(stoppingToken);
        }
    }

    private async Task RunCleanupOnceAsync(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var uploadService = scope.ServiceProvider.GetRequiredService<IVideoUploadService>();
            var cleaned = await uploadService.CleanupExpiredSessionsAsync(ct);
            if (cleaned > 0)
            {
                _logger.LogInformation("Cleaned up {Count} expired video upload session(s).", cleaned);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Error while cleaning up expired video upload sessions.");
        }
    }
}
