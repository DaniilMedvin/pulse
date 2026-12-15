using Microsoft.Extensions.Options;

namespace Pulse.Api.Checks;

public class CheckWorker(
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<CheckerOptions> options,
    ILogger<CheckWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.TickSeconds), time);
        do
        {
            try
            {
                // Воркер — синглтон, DbContext и SiteChecker — нет: свой scope на каждый тик
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<CheckRunner>().RunOnceAsync(stoppingToken);
            }
            // Упавший тик (база недоступна и т.п.) не должен убить воркер; отмена при остановке — не ошибка
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Check tick failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
