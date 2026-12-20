using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Pulse.Api.Data;
using Pulse.Api.Users;

namespace Pulse.Api.Status;

public static class StatusEndpoints
{
    // D12: одно деление полоски — одна проверка
    public const int RecentChecks = 60;

    public static void MapStatusEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/status", async (ClaimsPrincipal user, AppDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var userId = user.GetUserId();
            var now = time.GetUtcNowForDb();
            var since24h = now.AddHours(-24);
            var since7d = now.AddDays(-7);

            var monitors = await db.Monitors.AsNoTracking()
                .Where(m => m.UserId == userId)
                .OrderBy(m => m.Id)
                .Select(m => new { m.Id, m.Name, m.LastStatus })
                .ToListAsync(ct);

            // Оба периода одним проходом по 7 дням: строки за 24 ч — их часть, условные агрегаты вместо второго запроса
            // Фильтры ниже — ради скорости, не защиты: ответ собирается по monitors, чужое туда не попадёт; без них считали бы проверки всех пользователей
            var monitorIds = monitors.Select(m => m.Id).ToList();
            var stats = await db.Checks
                .Where(c => monitorIds.Contains(c.MonitorId) && c.CheckedAt >= since7d)
                .GroupBy(c => c.MonitorId)
                .Select(g => new
                {
                    MonitorId = g.Key,
                    Total7d = g.Count(),
                    Up7d = g.Count(c => c.IsUp),
                    Total24h = g.Count(c => c.CheckedAt >= since24h),
                    Up24h = g.Count(c => c.IsUp && c.CheckedAt >= since24h),
                    // Только удачные: таймаут в 10 000 мс исказил бы «скорость» — падение и так видно в uptime
                    AvgMs24h = g.Where(c => c.IsUp && c.CheckedAt >= since24h).Average(c => (double?)c.ResponseTimeMs),
                })
                .ToDictionaryAsync(s => s.MonitorId, ct);

            // Сырой SQL: LINQ с Take на монитор EF переводит в ROW_NUMBER по всей таблице — сортировка всех проверок, 280 мс на 780 тыс.
            // строк. LATERAL берёт по 60 строк с конца индекса (monitor_id, checked_at) на монитор — 0,1 мс
            var recent = (await db.Database.SqlQuery<RecentRow>($"""
                    SELECT c.monitor_id, c.checked_at, c.is_up, c.status_code, c.response_time_ms
                    FROM monitors AS m
                    CROSS JOIN LATERAL (
                        SELECT * FROM checks
                        WHERE monitor_id = m.id
                        ORDER BY checked_at DESC
                        LIMIT {RecentChecks}
                    ) AS c
                    WHERE m.user_id = {userId}
                    """).ToListAsync(ct))
                .ToLookup(c => c.MonitorId, c => new RecentCheck(c.CheckedAt, c.IsUp, c.StatusCode, c.ResponseTimeMs));

            var summaries = monitors.Select(m =>
            {
                // Старые слева, новые справа — как полоска на странице
                var lastChecks = recent[m.Id].OrderBy(c => c.CheckedAt).ToList();
                return stats.GetValueOrDefault(m.Id) is { } s
                    ? new MonitorSummary(m.Id, m.Name, m.LastStatus,
                        Uptime.Percent(s.Up24h, s.Total24h), Uptime.Percent(s.Up7d, s.Total7d),
                        s.AvgMs24h is { } avg ? (int)Math.Round(avg) : null, lastChecks)
                    : new MonitorSummary(m.Id, m.Name, m.LastStatus, null, null, null, lastChecks);
            });

            return new StatusResponse(now, summaries.ToList());
        });

    private record RecentRow(int MonitorId, DateTimeOffset CheckedAt, bool IsUp, int? StatusCode, int ResponseTimeMs);
}
