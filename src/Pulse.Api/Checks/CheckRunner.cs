using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pulse.Api.Data;
using Pulse.Api.Monitors;

namespace Pulse.Api.Checks;

public class CheckRunner(
    AppDbContext db,
    SiteChecker checker,
    TimeProvider time,
    IOptions<CheckerOptions> options,
    ILogger<CheckRunner> logger)
{
    public async Task RunOnceAsync(CancellationToken ct)
    {
        // Время начала тика, не конца проверки: иначе следующий тик сочтёт «ещё не пора» и проверка съедет на тик позже
        var now = time.GetUtcNowForDb();
        // Запас в полтика: now отстаёт от тика на случайные миллисекунды, и без запаса проверка через раз съезжает на тик позже
        var dueBy = now.AddSeconds(options.Value.TickSeconds / 2.0);

        var due = await db.Monitors
            .Where(m => m.LastCheckedAt == null || m.LastCheckedAt.Value.AddSeconds(m.IntervalSeconds) <= dueBy)
            .ToListAsync(ct);

        // DbContext не потокобезопасен: параллельно только HTTP, результаты по индексу, запись после
        var results = new CheckResult?[due.Count];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = options.Value.MaxParallelism, CancellationToken = ct };
        await Parallel.ForEachAsync(Enumerable.Range(0, due.Count), parallel, async (i, token) =>
        {
            try
            {
                results[i] = await checker.CheckAsync(due[i].Url, due[i].ExpectedStatus, token);
            }
            // Ошибка нашего кода, а не сайта: монитор не трогаем, остальные проверки идут дальше
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Check of monitor {MonitorId} failed", due[i].Id);
            }
        });

        for (var i = 0; i < due.Count; i++)
        {
            if (results[i] is not { } result)
                continue;

            var monitor = due[i];
            var status = result.IsUp ? MonitorStatus.Up : MonitorStatus.Down;
            logger.LogInformation("Monitor {MonitorId} {Url}: {Status} {StatusCode} in {ResponseTimeMs} ms {Error}",
                monitor.Id, monitor.Url, status, result.StatusCode, result.ResponseTimeMs, result.Error);
            if (status != monitor.LastStatus)
                logger.LogWarning("Monitor {MonitorId} {Name}: {OldStatus} -> {NewStatus}",
                    monitor.Id, monitor.Name, monitor.LastStatus, status);

            monitor.LastStatus = status;
            monitor.LastCheckedAt = now;
            db.Checks.Add(new Check
            {
                MonitorId = monitor.Id,
                CheckedAt = now,
                IsUp = result.IsUp,
                StatusCode = result.StatusCode,
                ResponseTimeMs = result.ResponseTimeMs,
                Error = result.Error,
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
