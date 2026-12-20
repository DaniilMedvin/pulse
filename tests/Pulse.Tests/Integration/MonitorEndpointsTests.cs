using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Checks;
using Pulse.Api.Data;
using Pulse.Api.Monitors;

namespace Pulse.Tests.Integration;

// База общая на все тесты: каждый работает со своими мониторами и не рассчитывает на пустую таблицу
[Collection(IntegrationCollection.Name)]
public class MonitorEndpointsTests(ApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly HttpClient _client = factory.CreateOwnerClient();

    [Fact]
    public async Task Post_valid_returns_201_with_location_and_unknown_status()
    {
        var response = await _client.PostAsJsonAsync("/api/monitors",
            new MonitorRequest("Example", "https://example.com", 60, 204));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"lastStatus\":\"Unknown\"", body);

        var created = JsonSerializer.Deserialize<MonitorResponse>(body, Json)!;
        Assert.Equal($"/api/monitors/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(("Example", "https://example.com", 60, 204), (created.Name, created.Url, created.IntervalSeconds, created.ExpectedStatus));
        Assert.Null(created.LastCheckedAt);
        Assert.True(created.CreatedAt > DateTimeOffset.UtcNow.AddMinutes(-1));

        var fetched = await _client.GetFromJsonAsync<MonitorResponse>(response.Headers.Location, Json);
        Assert.Equal(created, fetched);
    }

    [Fact]
    public async Task Post_invalid_returns_400_with_field_errors()
    {
        var response = await _client.PostAsJsonAsync("/api/monitors",
            new MonitorRequest("Bad", "ftp://example.com", 5));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Equal(["intervalSeconds", "url"], problem!.Errors.Keys.Order());
    }

    [Fact]
    public async Task Get_list_returns_created_monitors_ordered_by_id()
    {
        var first = await CreateAsync();
        var second = await CreateAsync();

        var list = (await _client.GetFromJsonAsync<List<MonitorResponse>>("/api/monitors", Json))!;

        Assert.Contains(first, list);
        Assert.Contains(second, list);
        Assert.Equal(list.Select(m => m.Id).Order(), list.Select(m => m.Id));
    }

    [Fact]
    public async Task Get_missing_returns_404()
    {
        var response = await _client.GetAsync("/api/monitors/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("https://changed.example.com", 200)]
    [InlineData("https://example.com", 301)]
    public async Task Put_changing_target_resets_status(string url, int expectedStatus)
    {
        var monitor = await CreateAsync();
        await MarkDownAsync(monitor.Id);

        var updated = await PutAsync(monitor.Id, new MonitorRequest("Renamed", url, 60, expectedStatus));

        Assert.Equal(MonitorStatus.Unknown, updated.LastStatus);
        Assert.Null(updated.LastCheckedAt);
        Assert.Null(await GetDownSinceAsync(monitor.Id));
        Assert.Equal(("Renamed", url, expectedStatus), (updated.Name, updated.Url, updated.ExpectedStatus));
    }

    [Fact]
    public async Task Put_changing_name_and_interval_keeps_status()
    {
        var monitor = await CreateAsync();
        await MarkUpAsync(monitor.Id);

        var updated = await PutAsync(monitor.Id, new MonitorRequest("Renamed", "https://example.com", 300));

        Assert.Equal(MonitorStatus.Up, updated.LastStatus);
        Assert.NotNull(updated.LastCheckedAt);
        Assert.Equal(("Renamed", 300), (updated.Name, updated.IntervalSeconds));
    }

    [Fact]
    public async Task Put_invalid_returns_400()
    {
        var monitor = await CreateAsync();

        var response = await _client.PutAsJsonAsync($"/api/monitors/{monitor.Id}",
            new MonitorRequest("", "https://example.com", 60));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Put_missing_returns_404()
    {
        var response = await _client.PutAsJsonAsync("/api/monitors/999999",
            new MonitorRequest("Example", "https://example.com", 60));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_returns_204_then_monitor_is_gone()
    {
        var monitor = await CreateAsync();

        var response = await _client.DeleteAsync($"/api/monitors/{monitor.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/monitors/{monitor.Id}")).StatusCode);
    }

    [Fact]
    public async Task Delete_removes_monitor_checks()
    {
        var monitor = await CreateAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Checks.Add(new Check { MonitorId = monitor.Id, CheckedAt = DateTimeOffset.UtcNow, IsUp = true, StatusCode = 200 });
            await db.SaveChangesAsync();
        }

        await _client.DeleteAsync($"/api/monitors/{monitor.Id}");

        using var check = factory.Services.CreateScope();
        Assert.Equal(0, await check.ServiceProvider.GetRequiredService<AppDbContext>()
            .Checks.CountAsync(c => c.MonitorId == monitor.Id));
    }

    [Fact]
    public async Task Delete_missing_returns_404()
    {
        var response = await _client.DeleteAsync("/api/monitors/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<MonitorResponse> CreateAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/monitors",
            new MonitorRequest("Example", "https://example.com", 60));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MonitorResponse>(Json))!;
    }

    private async Task<MonitorResponse> PutAsync(int id, MonitorRequest request)
    {
        var response = await _client.PutAsJsonAsync($"/api/monitors/{id}", request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MonitorResponse>(Json))!;
    }

    // Статус ставит воркер, которого ещё нет, — пишем прямо в базу
    private async Task MarkUpAsync(int id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Monitors.Where(m => m.Id == id).ExecuteUpdateAsync(s => s
            .SetProperty(m => m.LastStatus, MonitorStatus.Up)
            .SetProperty(m => m.LastCheckedAt, DateTimeOffset.UtcNow));
    }

    private async Task MarkDownAsync(int id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Monitors.Where(m => m.Id == id).ExecuteUpdateAsync(s => s
            .SetProperty(m => m.LastStatus, MonitorStatus.Down)
            .SetProperty(m => m.LastCheckedAt, DateTimeOffset.UtcNow)
            .SetProperty(m => m.DownSince, DateTimeOffset.UtcNow));
    }

    private async Task<DateTimeOffset?> GetDownSinceAsync(int id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Monitors.Where(m => m.Id == id).Select(m => m.DownSince).SingleAsync();
    }
}
