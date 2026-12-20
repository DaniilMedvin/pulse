using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;
using Pulse.Api.Status;
using Pulse.Api.Users;

namespace Pulse.Tests.Integration;

// Забытый фильтр по user_id открывает чужие данные — здесь каждый эндпоинт мониторов и сводки (D16)
[Collection(IntegrationCollection.Name)]
public class MonitorOwnershipTests(ApiFactory factory)
{
    private const string Password = "user-password";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly HttpClient _owner = factory.CreateOwnerClient();

    [Fact]
    public async Task Foreign_monitor_is_not_listed()
    {
        var (other, foreignId) = await OtherUserWithMonitorAsync();

        var mine = (await _owner.GetFromJsonAsync<List<MonitorResponse>>("/api/monitors", Json))!;
        var theirs = (await other.GetFromJsonAsync<List<MonitorResponse>>("/api/monitors", Json))!;

        Assert.DoesNotContain(mine, m => m.Id == foreignId);
        Assert.Equal([foreignId], theirs.Select(m => m.Id));
    }

    [Fact]
    public async Task Foreign_monitor_by_id_is_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync($"/api/monitors/{(await OtherUserWithMonitorAsync()).MonitorId}")).StatusCode);

    [Fact]
    public async Task Foreign_monitor_cannot_be_changed()
    {
        var (other, foreignId) = await OtherUserWithMonitorAsync();

        var response = await _owner.PutAsJsonAsync($"/api/monitors/{foreignId}", new MonitorRequest("Hijacked", "https://evil.example", 60));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Theirs", (await other.GetFromJsonAsync<MonitorResponse>($"/api/monitors/{foreignId}", Json))!.Name);
    }

    [Fact]
    public async Task Foreign_monitor_cannot_be_deleted()
    {
        var (other, foreignId) = await OtherUserWithMonitorAsync();

        var response = await _owner.DeleteAsync($"/api/monitors/{foreignId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync($"/api/monitors/{foreignId}")).StatusCode);
    }

    [Fact]
    public async Task Status_shows_only_own_monitors()
    {
        var (other, foreignId) = await OtherUserWithMonitorAsync();

        var mine = (await _owner.GetFromJsonAsync<StatusResponse>("/api/status", Json))!;
        var theirs = (await other.GetFromJsonAsync<StatusResponse>("/api/status", Json))!;

        Assert.DoesNotContain(mine.Monitors, m => m.Id == foreignId);
        Assert.Equal([foreignId], theirs.Monitors.Select(m => m.Id));
    }

    [Fact]
    public async Task Foreign_checks_do_not_leak_into_status()
    {
        var (other, foreignId) = await OtherUserWithMonitorAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Checks.Add(new Check { MonitorId = foreignId, CheckedAt = DateTimeOffset.UtcNow, IsUp = true, ResponseTimeMs = 5 });
            await db.SaveChangesAsync();
        }

        var theirs = (await other.GetFromJsonAsync<StatusResponse>("/api/status", Json))!;

        Assert.Single(Assert.Single(theirs.Monitors).LastChecks);
    }

    [Fact]
    public async Task Deleting_user_deletes_their_monitors_and_checks()
    {
        var (_, foreignId) = await OtherUserWithMonitorAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Checks.Add(new Check { MonitorId = foreignId, CheckedAt = DateTimeOffset.UtcNow, IsUp = true, ResponseTimeMs = 5 });
        await db.SaveChangesAsync();
        var userId = await db.Monitors.Where(m => m.Id == foreignId).Select(m => m.UserId).SingleAsync();

        var response = await _owner.DeleteAsync($"/api/users/{userId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(await db.Monitors.AnyAsync(m => m.Id == foreignId));
        Assert.False(await db.Checks.AnyAsync(c => c.MonitorId == foreignId));
    }

    private async Task<(HttpClient Client, int MonitorId)> OtherUserWithMonitorAsync()
    {
        var login = $"o-{Guid.NewGuid():N}"[..12];
        (await _owner.PostAsJsonAsync("/api/users", new CreateUserRequest(login, Password))).EnsureSuccessStatusCode();
        var client = factory.CreateSignedInClient(login, Password);

        var response = await client.PostAsJsonAsync("/api/monitors", new MonitorRequest("Theirs", "https://example.com/theirs", 60));
        response.EnsureSuccessStatusCode();
        return (client, (await response.Content.ReadFromJsonAsync<MonitorResponse>(Json))!.Id);
    }
}
