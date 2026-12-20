using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pulse.Api.Data;
using Pulse.Api.Monitors;
using Pulse.Api.Notifications;

namespace Pulse.Api.Checks;

public class CheckRunner(
    AppDbContext db,
    SiteChecker checker,
    TelegramNotifier notifier,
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

        var messages = new List<(int UserId, string Text)>();
        for (var i = 0; i < due.Count; i++)
        {
            if (results[i] is not { } result)
                continue;

            var monitor = due[i];
            var oldStatus = monitor.LastStatus;
            var status = result.IsUp ? MonitorStatus.Up : MonitorStatus.Down;
            logger.LogInformation("Monitor {MonitorId} {Url}: {Status} {StatusCode} in {ResponseTimeMs} ms {Error}",
                monitor.Id, monitor.Url, status, result.StatusCode, result.ResponseTimeMs, result.Error);
            if (status != oldStatus)
                logger.LogWarning("Monitor {MonitorId} {Name}: {OldStatus} -> {NewStatus}",
                    monitor.Id, monitor.Name, oldStatus, status);

            if (StatusTransition.ShouldNotify(oldStatus, status))
                messages.Add((monitor.UserId, StatusMessage.Format(monitor, result, now - monitor.DownSince)));

            // Только на переходе: Down → Down не сдвигает начало падения (D14)
            if (status == MonitorStatus.Down && oldStatus != MonitorStatus.Down)
                monitor.DownSince = now;
            else if (status == MonitorStatus.Up)
                monitor.DownSince = null;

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

        // После сохранения: упади SaveChanges после отправки — статус не записан, и следующий тик прислал бы то же сообщение ещё раз
        // shortcut: по одному и в тике — при лежащем Telegram тик ждёт до 10 с на сообщение; при десятках мониторов — очередь (Channel) в отдельном воркере
        if (messages.Count == 0)
            return;

        // Боты владельцев — одним запросом и только когда есть что слать: обычный тик в users не ходит (D16)
        var userIds = messages.Select(m => m.UserId).Distinct().ToList();
        var bots = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.TelegramBotToken != null && u.TelegramChatId != null)
            .Select(u => new { u.Id, Token = u.TelegramBotToken!, ChatId = u.TelegramChatId! })
            .ToDictionaryAsync(u => u.Id, ct);

        foreach (var (userId, text) in messages)
        {
            if (bots.TryGetValue(userId, out var bot))
                await notifier.SendAsync(bot.Token, bot.ChatId, text, ct);
            else
                logger.LogInformation("User {UserId} has no Telegram bot, status change is not sent", userId);
        }
    }
}
