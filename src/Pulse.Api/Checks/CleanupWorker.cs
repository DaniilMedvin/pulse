using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pulse.Api.Data;

namespace Pulse.Api.Checks;

public class CleanupWorker(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<CheckerOptions> options,
    ILogger<CleanupWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retentionDays = options.Value.RetentionDays;
        using var timer = new PeriodicTimer(Period, time);
        // Первый проход сразу: таймер сработает только через сутки, а приложение может перезапускаться чаще
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var deleted = await DeleteOldChecksAsync(db, time.GetUtcNow(), retentionDays, stoppingToken);
                logger.LogInformation("Deleted {Count} checks older than {Days} days", deleted, retentionDays);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Checks cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static Task<int> DeleteOldChecksAsync(AppDbContext db, DateTimeOffset now, int retentionDays, CancellationToken ct)
    {
        var cutoff = now.AddDays(-retentionDays);
        return db.Checks.Where(c => c.CheckedAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
