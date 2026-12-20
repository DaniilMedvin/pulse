using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Pulse.Api.Data;
using Pulse.Api.Users;

namespace Pulse.Api.Monitors;

public static class MonitorEndpoints
{
    public static void MapMonitorEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/monitors");

        // Каждый запрос — только мониторы вошедшего; чужой id отвечает 404, как несуществующий (D16)
        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await db.Monitors.AsNoTracking()
                .Where(m => m.UserId == user.GetUserId())
                .OrderBy(m => m.Id)
                .Select(m => MonitorResponse.From(m))
                .ToListAsync(ct));

        group.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await db.Monitors.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id && m.UserId == user.GetUserId(), ct) is { } monitor
                ? Results.Ok(MonitorResponse.From(monitor))
                : Results.NotFound());

        group.MapPost("/", async (MonitorRequest request, ClaimsPrincipal user, AppDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var errors = request.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var monitor = new SiteMonitor
            {
                UserId = user.GetUserId(),
                Name = request.Name,
                Url = request.Url,
                IntervalSeconds = request.IntervalSeconds,
                ExpectedStatus = request.ExpectedStatus,
                CreatedAt = time.GetUtcNowForDb(),
            };
            db.Monitors.Add(monitor);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/monitors/{monitor.Id}", MonitorResponse.From(monitor));
        });

        group.MapPut("/{id:int}", async (int id, MonitorRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var errors = request.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            var monitor = await db.Monitors.FirstOrDefaultAsync(m => m.Id == id && m.UserId == user.GetUserId(), ct);
            if (monitor is null)
                return Results.NotFound();

            // Старый статус относится к другой цели проверки; null — воркер проверит на ближайшем тике
            if (monitor.Url != request.Url || monitor.ExpectedStatus != request.ExpectedStatus)
            {
                monitor.LastStatus = MonitorStatus.Unknown;
                monitor.LastCheckedAt = null;
                monitor.DownSince = null;
            }

            monitor.Name = request.Name;
            monitor.Url = request.Url;
            monitor.IntervalSeconds = request.IntervalSeconds;
            monitor.ExpectedStatus = request.ExpectedStatus;
            await db.SaveChangesAsync(ct);

            return Results.Ok(MonitorResponse.From(monitor));
        });

        group.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await db.Monitors.Where(m => m.Id == id && m.UserId == user.GetUserId()).ExecuteDeleteAsync(ct) == 0
                ? Results.NotFound()
                : Results.NoContent());
    }
}
