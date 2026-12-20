using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;
using Pulse.Api.Status;

namespace Pulse.Tests.Integration;

// База общая: в ответе есть и чужие мониторы — ищем свои по id
[Collection(IntegrationCollection.Name)]
public class StatusEndpointsTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Micro = TimeSpan.FromMicroseconds(1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly WebApplicationFactory<Program> _app;

    public StatusEndpointsTests(ApiFactory factory) =>
        _app = factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
            services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now))));

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Uptime_and_average_match_hand_computed_values()
    {
        // 24 ч: -1h up 100, -2h down 10000, -3h up 300, ровно -24h up 200 → 3 из 4 = 75 %, среднее удачных (100+300+200)/3 = 200
        // 7 д: плюс -24h-1мкс down и ровно -7d up → 4 из 6 = 66,66 %; -7d-1мкс за пределами
        var id = await AddMonitorAsync(MonitorStatus.Up,
            (Now.AddHours(-1), true, 100),
            (Now.AddHours(-2), false, 10000),
            (Now.AddHours(-3), true, 300),
            (Now.AddHours(-24), true, 200),
            (Now.AddHours(-24) - Micro, false, 50),
            (Now.AddDays(-7), true, 50),
            (Now.AddDays(-7) - Micro, false, 50));

        var monitor = await GetSummaryAsync(id);

        Assert.Equal((MonitorStatus.Up, 75, 66.66, 200), (monitor.Status, monitor.Uptime24h, monitor.Uptime7d, monitor.AvgResponseMs24h));
    }

    [Fact]
    public async Task Monitor_without_recent_checks_has_nulls()
    {
        var empty = await AddMonitorAsync(MonitorStatus.Unknown);
        var stale = await AddMonitorAsync(MonitorStatus.Down, (Now.AddDays(-8), false, 50));

        Assert.Equal((MonitorStatus.Unknown, (double?)null, (double?)null, (int?)null), Snapshot(await GetSummaryAsync(empty)));
        Assert.Equal((MonitorStatus.Down, (double?)null, (double?)null, (int?)null), Snapshot(await GetSummaryAsync(stale)));
    }

    [Fact]
    public async Task Only_failures_in_24h_give_zero_uptime_and_no_average()
    {
        var id = await AddMonitorAsync(MonitorStatus.Down, (Now.AddHours(-1), false, 10000), (Now.AddDays(-2), true, 100));

        Assert.Equal((MonitorStatus.Down, 0, 50, (int?)null), Snapshot(await GetSummaryAsync(id)));
    }

    [Fact]
    public async Task Response_has_no_url_and_no_error()
    {
        var id = await AddMonitorAsync(MonitorStatus.Down, (Now.AddHours(-1), false, 10000));

        var body = await _app.CreateOwnerClient().GetStringAsync("/api/status");

        Assert.Contains($"\"id\":{id}", body);
        Assert.DoesNotContain("example.com", body);
        Assert.DoesNotContain("Secret error", body);
        Assert.Equal(Now, JsonSerializer.Deserialize<StatusResponse>(body, Json)!.GeneratedAt);
    }

    [Fact]
    public async Task Last_checks_are_the_newest_sixty_oldest_first()
    {
        var checks = Enumerable.Range(0, StatusEndpoints.RecentChecks + 1)
            .Select(i => (Now.AddMinutes(-i), i % 2 == 0, 100 + i))
            .ToArray();
        var id = await AddMonitorAsync(MonitorStatus.Up, checks);
        var other = await AddMonitorAsync(MonitorStatus.Up, (Now.AddMinutes(-1), false, 999));

        var lastChecks = (await GetSummaryAsync(id)).LastChecks;

        Assert.Equal(StatusEndpoints.RecentChecks, lastChecks.Count);
        Assert.Equal(Now.AddMinutes(-(StatusEndpoints.RecentChecks - 1)), lastChecks[0].CheckedAt);
        Assert.Equal(new RecentCheck(Now, true, 200, 100), lastChecks[^1]);
        Assert.Equal(new RecentCheck(Now.AddMinutes(-1), false, null, 999), Assert.Single((await GetSummaryAsync(other)).LastChecks));
    }

    [Fact]
    public async Task Monitor_without_checks_has_empty_bar() =>
        Assert.Empty((await GetSummaryAsync(await AddMonitorAsync(MonitorStatus.Unknown))).LastChecks);

    // Нет N+1: число запросов не растёт с числом мониторов (в общей базе их десятки от других тестов). Плюс один — проверка пользователя из cookie
    [Fact]
    public async Task Status_takes_three_queries_regardless_of_monitor_count()
    {
        for (var i = 0; i < 3; i++)
            await AddMonitorAsync(MonitorStatus.Up, (Now.AddMinutes(-1), true, 100));
        var logs = new ListLoggerProvider();
        using var app = _app.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(logs)));
        var client = app.CreateOwnerClient();
        await client.GetStringAsync("/health");
        logs.Entries.Clear();

        await client.GetStringAsync("/api/status");

        var queries = logs.Entries
            .Where(e => e.Category == "Microsoft.EntityFrameworkCore.Database.Command" && e.Message.StartsWith("Executed DbCommand"))
            .ToList();
        Assert.Single(queries, q => q.Message.Contains("FROM users"));
        Assert.Equal(3, queries.Count(q => !q.Message.Contains("FROM users")));
    }

    private async Task<MonitorSummary> GetSummaryAsync(int id)
    {
        var response = await _app.CreateOwnerClient().GetFromJsonAsync<StatusResponse>("/api/status", Json);
        return response!.Monitors.Single(m => m.Id == id);
    }

    private async Task<int> AddMonitorAsync(MonitorStatus status, params (DateTimeOffset At, bool IsUp, int Ms)[] checks)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var monitor = new SiteMonitor
        {
            UserId = db.OwnerId(),
            Name = "Status test",
            Url = $"https://example.com/{Guid.NewGuid()}",
            IntervalSeconds = 60,
            ExpectedStatus = 200,
            LastStatus = status,
            CreatedAt = Now.AddDays(-30),
        };
        db.Monitors.Add(monitor);
        await db.SaveChangesAsync();

        db.Checks.AddRange(checks.Select(c => new Check
        {
            MonitorId = monitor.Id,
            CheckedAt = c.At,
            IsUp = c.IsUp,
            StatusCode = c.IsUp ? 200 : null,
            ResponseTimeMs = c.Ms,
            Error = c.IsUp ? null : "Secret error",
        }));
        await db.SaveChangesAsync();
        return monitor.Id;
    }

    private static (MonitorStatus, double?, double?, int?) Snapshot(MonitorSummary m) =>
        (m.Status, m.Uptime24h, m.Uptime7d, m.AvgResponseMs24h);
}
