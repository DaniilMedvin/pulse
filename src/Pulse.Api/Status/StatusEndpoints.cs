using Microsoft.EntityFrameworkCore;
using Pulse.Api.Data;

namespace Pulse.Api.Status;

public static class StatusEndpoints
{
    public static void MapStatusEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/status", async (AppDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var now = time.GetUtcNowForDb();
            var since24h = now.AddHours(-24);
            var since7d = now.AddDays(-7);

            var monitors = await db.Monitors.AsNoTracking()
                .OrderBy(m => m.Id)
                .Select(m => new { m.Id, m.Name, m.LastStatus })
                .ToListAsync(ct);

            // Оба периода одним проходом по 7 дням: строки за 24 ч — их часть, условные агрегаты вместо второго запроса
            var stats = await db.Checks
                .Where(c => c.CheckedAt >= since7d)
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

            var summaries = monitors.Select(m => stats.GetValueOrDefault(m.Id) is { } s
                ? new MonitorSummary(m.Id, m.Name, m.LastStatus,
                    Uptime.Percent(s.Up24h, s.Total24h), Uptime.Percent(s.Up7d, s.Total7d),
                    s.AvgMs24h is { } avg ? (int)Math.Round(avg) : null, [])
                : new MonitorSummary(m.Id, m.Name, m.LastStatus, null, null, null, []));

            return new StatusResponse(now, summaries.ToList());
        });
}
