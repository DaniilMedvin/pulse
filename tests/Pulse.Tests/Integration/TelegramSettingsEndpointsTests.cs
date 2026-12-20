using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pulse.Api.Data;
using Pulse.Api.Notifications;
using Pulse.Api.Users;

namespace Pulse.Tests.Integration;

// Каждый тест на своём новом пользователе: настройки владельца ApiFactory не трогаем
[Collection(IntegrationCollection.Name)]
public class TelegramSettingsEndpointsTests(ApiFactory factory)
{
    private const string Token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw";

    [Fact]
    public async Task New_user_has_no_bot()
    {
        var user = await factory.CreateUserClientAsync();

        Assert.Equal(new TelegramSettingsResponse(false, null), await user.GetFromJsonAsync<TelegramSettingsResponse>("/api/me/telegram"));
    }

    [Fact]
    public async Task Put_saves_bot_and_never_returns_token()
    {
        var user = await factory.CreateUserClientAsync();

        var response = await user.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest($" {Token} ", " 42 "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(Token, await response.Content.ReadAsStringAsync());
        var get = await user.GetStringAsync("/api/me/telegram");
        Assert.DoesNotContain(Token, get);
        Assert.Equal(new TelegramSettingsResponse(true, "42"), await user.GetFromJsonAsync<TelegramSettingsResponse>("/api/me/telegram"));
        Assert.Equal((Token, "42"), await StoredAsync(user));
    }

    [Fact]
    public async Task Put_without_token_keeps_saved_token()
    {
        var user = await factory.CreateUserClientAsync();
        await user.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest(Token, "42"));

        var response = await user.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest(null, "-100500"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((Token, "-100500"), await StoredAsync(user));
    }

    [Fact]
    public async Task Put_without_token_when_none_saved_is_400()
    {
        var user = await factory.CreateUserClientAsync();

        var response = await user.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest("", "42"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("botToken", (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
        Assert.Equal(new TelegramSettingsResponse(false, null), await user.GetFromJsonAsync<TelegramSettingsResponse>("/api/me/telegram"));
    }

    [Fact]
    public async Task Invalid_token_is_400_and_not_saved()
    {
        var user = await factory.CreateUserClientAsync();

        var response = await user.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest("1:abc/../getMe", "42"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal((null, null), await StoredAsync(user));
    }

    [Fact]
    public async Task Delete_removes_bot()
    {
        var user = await factory.CreateUserClientAsync();
        await user.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest(Token, "42"));

        var response = await user.DeleteAsync("/api/me/telegram");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal((null, null), await StoredAsync(user));
    }

    [Fact]
    public async Task Settings_belong_to_signed_in_user_only()
    {
        var first = await factory.CreateUserClientAsync();
        var second = await factory.CreateUserClientAsync();

        await first.PutAsJsonAsync("/api/me/telegram", new TelegramSettingsRequest(Token, "42"));
        await second.DeleteAsync("/api/me/telegram");

        Assert.Equal((Token, "42"), await StoredAsync(first));
        Assert.Equal(new TelegramSettingsResponse(false, null), await second.GetFromJsonAsync<TelegramSettingsResponse>("/api/me/telegram"));
    }

    private async Task<(string? Token, string? ChatId)> StoredAsync(HttpClient user)
    {
        var login = (await user.GetFromJsonAsync<MeResponse>("/api/auth/me"))!.Login;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Users.AsNoTracking().SingleAsync(u => u.Login == login);
        return (stored.TelegramBotToken, stored.TelegramChatId);
    }
}
