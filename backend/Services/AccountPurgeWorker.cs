namespace backend.Services;

/// <summary>
/// Runs <see cref="AccountDeletionService.PurgeDueAsync"/> at startup and then hourly. If the API is down when an
/// account falls due, the account is purged at the next run, never skipped.
/// </summary>
public sealed class AccountPurgeWorker(IServiceScopeFactory scopeFactory, ILogger<AccountPurgeWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider
                    .GetRequiredService<AccountDeletionService>()
                    .PurgeDueAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Account purge run failed; retrying at the next interval.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
