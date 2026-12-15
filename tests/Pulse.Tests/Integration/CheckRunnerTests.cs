using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;

namespace Pulse.Tests.Integration;

// Тик вызывается вручную на FakeTimeProvider и подменённой сети. База общая: каждый тест смотрит только на свои мониторы
[Collection(IntegrationCollection.Name)]
public class CheckRunnerTests : IDisposable
{
    // 3, а не 2: без настройки ForEachAsync берёт число ядер — лимит, равный ему, тест бы не отличил
    private const int MaxParallelism = 3;
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(Start);
    private readonly WebApplicationFactory<Program> _app;
    private Func<HttpRequestMessage, Task<HttpResponseMessage>> _send = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

    public CheckRunnerTests(ApiFactory factory) =>
        _app = factory.WithWebHostBuilder(b => b
            .UseSetting("Checker:MaxParallelism", MaxParallelism.ToString())
            .UseSetting("Checker:TickSeconds", "5")
            .ConfigureServices(services =>
            {
                services.AddSingleton<TimeProvider>(_time);
                services.AddHttpClient<SiteChecker>()
                    .ConfigurePrimaryHttpMessageHandler(() => new StubHandler((request, _) => _send(request)));
            }));

    public void Dispose() => _app.Dispose();

    // Интервал 30 с, тик 5 с: пора, когда до срока осталось не больше полутика — прошло 27,5 с
    [Theory]
    [InlineData(27_499, false)]
    [InlineData(27_500, true)]
    [InlineData(30_000, true)]
    public async Task Monitor_is_checked_when_interval_minus_half_tick_has_passed(int msAgo, bool checkedNow)
    {
        var lastChecked = Start.AddMilliseconds(-msAgo);
        var id = await AddMonitorAsync(intervalSeconds: 30, lastCheckedAt: lastChecked);

        await RunOnceAsync();

        var monitor = await GetAsync(id);
        Assert.Equal(checkedNow ? Start : lastChecked, monitor.LastCheckedAt);
    }

    [Fact]
    public async Task Check_sets_status_and_tick_start_time_even_if_check_takes_time()
    {
        var up = await AddMonitorAsync(url: UniqueUrl("up"));
        var down = await AddMonitorAsync(url: UniqueUrl("down"));
        _send = request =>
        {
            _time.Advance(TimeSpan.FromMilliseconds(300));
            var code = request.RequestUri!.AbsolutePath.StartsWith("/down") ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(code));
        };

        await RunOnceAsync();

        Assert.Equal((MonitorStatus.Up, Start), Snapshot(await GetAsync(up)));
        Assert.Equal((MonitorStatus.Down, Start), Snapshot(await GetAsync(down)));
    }

    [Fact]
    public async Task Each_check_is_saved_as_a_row()
    {
        var up = await AddMonitorAsync(url: UniqueUrl("up"));
        var refused = await AddMonitorAsync(url: UniqueUrl("refused"));
        _send = request =>
        {
            if (request.RequestUri!.AbsolutePath.StartsWith("/refused"))
                throw new HttpRequestException("Connection refused");
            _time.Advance(TimeSpan.FromMilliseconds(120));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        };

        await RunOnceAsync();

        var upCheck = Assert.Single(await GetChecksAsync(up));
        Assert.Equal((Start, true, 200, 120, (string?)null),
            (upCheck.CheckedAt, upCheck.IsUp, upCheck.StatusCode, upCheck.ResponseTimeMs, upCheck.Error));
        var refusedCheck = Assert.Single(await GetChecksAsync(refused));
        Assert.Equal((Start, false, (int?)null, "Connection refused"),
            (refusedCheck.CheckedAt, refusedCheck.IsUp, refusedCheck.StatusCode, refusedCheck.Error));
    }

    [Fact]
    public async Task Unexpected_error_in_one_check_does_not_stop_others()
    {
        var broken = await AddMonitorAsync(url: UniqueUrl("broken"));
        var healthy = await AddMonitorAsync(url: UniqueUrl("healthy"));
        _send = request => request.RequestUri!.AbsolutePath.StartsWith("/broken")
            ? throw new InvalidOperationException("bug")
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

        await RunOnceAsync();

        Assert.Equal((MonitorStatus.Unknown, null), Snapshot(await GetAsync(broken)));
        Assert.Empty(await GetChecksAsync(broken));
        Assert.Equal((MonitorStatus.Up, Start), Snapshot(await GetAsync(healthy)));
        Assert.Single(await GetChecksAsync(healthy));
    }

    [Fact]
    public async Task Checks_run_in_parallel_up_to_the_limit()
    {
        for (var i = 0; i < MaxParallelism * 2; i++)
            await AddMonitorAsync();
        int current = 0, max = 0;
        _send = async _ =>
        {
            var now = Interlocked.Increment(ref current);
            InterlockedMax(ref max, now);
            await Task.Delay(50);
            Interlocked.Decrement(ref current);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

        await RunOnceAsync();

        Assert.Equal(MaxParallelism, max);
    }

    private async Task RunOnceAsync()
    {
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CheckRunner>().RunOnceAsync(CancellationToken.None);
    }

    private async Task<int> AddMonitorAsync(string? url = null, int intervalSeconds = 60, DateTimeOffset? lastCheckedAt = null)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var monitor = new SiteMonitor
        {
            Name = "Test",
            Url = url ?? UniqueUrl("site"),
            IntervalSeconds = intervalSeconds,
            ExpectedStatus = 200,
            LastCheckedAt = lastCheckedAt,
            CreatedAt = Start,
        };
        db.Monitors.Add(monitor);
        await db.SaveChangesAsync();
        return monitor.Id;
    }

    private async Task<SiteMonitor> GetAsync(int id)
    {
        using var scope = _app.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Monitors.FindAsync(id))!;
    }

    private async Task<List<Check>> GetChecksAsync(int monitorId)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Checks.Where(c => c.MonitorId == monitorId).ToListAsync();
    }

    private static (MonitorStatus, DateTimeOffset?) Snapshot(SiteMonitor m) => (m.LastStatus, m.LastCheckedAt);

    private static string UniqueUrl(string path) => $"https://example.com/{path}/{Guid.NewGuid()}";

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
    }
}
