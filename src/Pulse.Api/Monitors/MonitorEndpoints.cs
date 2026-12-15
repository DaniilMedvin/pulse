using Microsoft.EntityFrameworkCore;
using Pulse.Api.Data;

namespace Pulse.Api.Monitors;

public static class MonitorEndpoints
{
    public static void MapMonitorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/monitors");

        group.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            await db.Monitors.AsNoTracking()
                .OrderBy(m => m.Id)
                .Select(m => MonitorResponse.From(m))
                .ToListAsync(ct));

        group.MapGet("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
            await db.Monitors.FindAsync([id], ct) is { } monitor
                ? Results.Ok(MonitorResponse.From(monitor))
                : Results.NotFound());

        group.MapPost("/", async (MonitorRequest request, AppDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var errors = request.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var now = time.GetUtcNow();
            var monitor = new SiteMonitor
            {
                Name = request.Name,
                Url = request.Url,
                IntervalSeconds = request.IntervalSeconds,
                ExpectedStatus = request.ExpectedStatus,
                // PostgreSQL хранит микросекунды, .NET — 100 нс: без обрезки ответ POST разойдётся с GET
                CreatedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)),
            };
            db.Monitors.Add(monitor);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/monitors/{monitor.Id}", MonitorResponse.From(monitor));
        });

        group.MapPut("/{id:int}", async (int id, MonitorRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var errors = request.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var monitor = await db.Monitors.FindAsync([id], ct);
            if (monitor is null)
                return Results.NotFound();

            // Старый статус относится к другой цели проверки; null — воркер проверит на ближайшем тике
            if (monitor.Url != request.Url || monitor.ExpectedStatus != request.ExpectedStatus)
            {
                monitor.LastStatus = MonitorStatus.Unknown;
                monitor.LastCheckedAt = null;
            }

            monitor.Name = request.Name;
            monitor.Url = request.Url;
            monitor.IntervalSeconds = request.IntervalSeconds;
            monitor.ExpectedStatus = request.ExpectedStatus;
            await db.SaveChangesAsync(ct);

            return Results.Ok(MonitorResponse.From(monitor));
        });

        group.MapDelete("/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
            await db.Monitors.Where(m => m.Id == id).ExecuteDeleteAsync(ct) == 0
                ? Results.NotFound()
                : Results.NoContent());
    }
}
