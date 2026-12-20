using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;

namespace Pulse.Tests.Integration;

// Время — 2000 год: чистка трогает только строки старше среза, проверки других тестов (2026) не задеты
[Collection(IntegrationCollection.Name)]
public class CleanupWorkerTests(ApiFactory factory)
{
    private const int RetentionDays = 30;
    private static readonly DateTimeOffset Now = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Now.AddDays(-RetentionDays);

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task Check_older_than_retention_is_deleted(int microsecondsBeforeCutoff, bool kept)
    {
        var id = await AddCheckAsync(Cutoff.AddMicroseconds(-microsecondsBeforeCutoff));

        using (var scope = factory.Services.CreateScope())
            await CleanupWorker.DeleteOldChecksAsync(
                scope.ServiceProvider.GetRequiredService<AppDbContext>(), Now, RetentionDays, CancellationToken.None);

        Assert.Equal(kept, await ExistsAsync(factory.Services, id));
    }

    [Fact]
    public async Task Worker_cleans_on_start_and_again_after_a_day()
    {
        var time = new FakeTimeProvider(Now);
        var old = await AddCheckAsync(Cutoff.AddHours(-1));
        var fresh = await AddCheckAsync(Cutoff.AddHours(1));
        using var app = factory.WithWebHostBuilder(b => b
            .UseSetting("Checker:RetentionDays", RetentionDays.ToString())
            .ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(time);
                services.AddHostedService<CleanupWorker>();
            }));

        _ = app.Services; // запускает хост, а с ним воркер
        await WaitUntilDeletedAsync(app.Services, old);
        // Удаление — один DELETE: старой строки нет, значит проход завершён и свежую он оставил
        Assert.True(await ExistsAsync(app.Services, fresh));

        time.Advance(CleanupWorker.Period);
        await WaitUntilDeletedAsync(app.Services, fresh);
    }

    private async Task<long> AddCheckAsync(DateTimeOffset checkedAt)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var monitor = new SiteMonitor
        {
            UserId = db.OwnerId(),
            Name = "Cleanup",
            Url = $"https://example.com/cleanup/{Guid.NewGuid()}",
            IntervalSeconds = 60,
            ExpectedStatus = 200,
            CreatedAt = Now,
        };
        db.Monitors.Add(monitor);
        await db.SaveChangesAsync();
        var check = new Check { MonitorId = monitor.Id, CheckedAt = checkedAt, IsUp = true, StatusCode = 200 };
        db.Checks.Add(check);
        await db.SaveChangesAsync();
        return check.Id;
    }

    private static async Task<bool> ExistsAsync(IServiceProvider services, long id)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Checks.AnyAsync(c => c.Id == id);
    }

    // Воркер живёт своим циклом — ждём результат в базе, но не дольше 10 с настоящего времени
    private static async Task WaitUntilDeletedAsync(IServiceProvider services, long id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!timeout.IsCancellationRequested)
        {
            if (!await ExistsAsync(services, id))
                return;
            await Task.Delay(50);
        }
        Assert.Fail($"Проверка {id} не удалена за 10 с");
    }
}
