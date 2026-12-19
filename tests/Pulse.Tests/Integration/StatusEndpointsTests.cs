using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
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

        var body = await _app.CreateClient().GetStringAsync("/api/status");

        Assert.Contains($"\"id\":{id}", body);
        Assert.DoesNotContain("example.com", body);
        Assert.DoesNotContain("Secret error", body);
        Assert.Equal(Now, JsonSerializer.Deserialize<StatusResponse>(body, Json)!.GeneratedAt);
    }

    private async Task<MonitorSummary> GetSummaryAsync(int id)
    {
        var response = await _app.CreateClient().GetFromJsonAsync<StatusResponse>("/api/status", Json);
        return response!.Monitors.Single(m => m.Id == id);
    }

    private async Task<int> AddMonitorAsync(MonitorStatus status, params (DateTimeOffset At, bool IsUp, int Ms)[] checks)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var monitor = new SiteMonitor
        {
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
