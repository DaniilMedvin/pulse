using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class CheckWorkerTests(ApiFactory factory)
{
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Worker_checks_on_start_and_again_when_interval_passes()
    {
        var time = new FakeTimeProvider(Start);
        var id = await AddMonitorAsync(intervalSeconds: 10);
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(time);
            services.AddHttpClient<SiteChecker>().ConfigurePrimaryHttpMessageHandler(() =>
                new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
            services.AddHostedService<CheckWorker>();
        }));

        _ = app.Services; // запускает хост, а с ним воркер
        await WaitForLastCheckedAsync(app.Services, id, Start);

        time.Advance(TimeSpan.FromSeconds(10));
        await WaitForLastCheckedAsync(app.Services, id, Start.AddSeconds(10));
    }

    private async Task<int> AddMonitorAsync(int intervalSeconds)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var monitor = new SiteMonitor
        {
            UserId = db.OwnerId(),
            Name = "Worker",
            Url = $"https://example.com/worker/{Guid.NewGuid()}",
            IntervalSeconds = intervalSeconds,
            ExpectedStatus = 200,
            CreatedAt = Start,
        };
        db.Monitors.Add(monitor);
        await db.SaveChangesAsync();
        return monitor.Id;
    }

    // Воркер живёт своим циклом — ждём результат в базе, но не дольше 10 с настоящего времени
    private static async Task WaitForLastCheckedAsync(IServiceProvider services, int id, DateTimeOffset expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        DateTimeOffset? actual = null;
        while (!timeout.IsCancellationRequested)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            actual = await db.Monitors.Where(m => m.Id == id).Select(m => m.LastCheckedAt).SingleAsync();
            if (actual == expected)
                return;
            await Task.Delay(50);
        }
        Assert.Fail($"LastCheckedAt: ждали {expected:O}, в базе {actual:O}");
    }
}
