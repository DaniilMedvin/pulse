using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pulse.Api.Notifications;

namespace Pulse.Tests.Unit;

public class TelegramNotifierTests
{
    private readonly ListLoggerProvider _logs = new();

    [Fact]
    public async Task Posts_text_to_chat()
    {
        HttpRequestMessage? sent = null;
        string? body = null;
        var notifier = Create(async (request, ct) =>
        {
            sent = request;
            body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await notifier.SendAsync("🔴 упал", CancellationToken.None);

        Assert.Equal(HttpMethod.Post, sent!.Method);
        Assert.Equal("https://api.telegram.org/bot123:abc/sendMessage", sent.RequestUri!.ToString());
        var json = JsonDocument.Parse(body!).RootElement;
        Assert.Equal("42", json.GetProperty("chat_id").GetString());
        Assert.Equal("🔴 упал", json.GetProperty("text").GetString());
        Assert.Empty(_logs.Entries);
    }

    [Fact]
    public async Task Disabled_sends_nothing()
    {
        var calls = 0;
        var notifier = Create((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }, token: "");

        await notifier.SendAsync("text", CancellationToken.None);

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Rejected_message_is_logged_not_thrown()
    {
        var notifier = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"ok":false,"description":"Bad Request: chat not found"}"""),
        }));

        await notifier.SendAsync("text", CancellationToken.None);

        var entry = Assert.Single(_logs.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("400", entry.Message);
        Assert.Contains("chat not found", entry.Message);
    }

    [Fact]
    public async Task Network_error_is_logged_not_thrown()
    {
        var notifier = Create((_, _) => throw new HttpRequestException("Name or service not known (api.telegram.org:443)"));

        await notifier.SendAsync("text", CancellationToken.None);

        Assert.Equal(LogLevel.Warning, Assert.Single(_logs.Entries).Level);
    }

    [Fact]
    public async Task Timeout_is_logged_not_thrown()
    {
        var notifier = Create(Hang, timeout: TimeSpan.FromMilliseconds(50));

        await notifier.SendAsync("text", CancellationToken.None);

        Assert.Equal(LogLevel.Warning, Assert.Single(_logs.Entries).Level);
    }

    [Fact]
    public async Task Shutdown_is_rethrown_not_logged()
    {
        var notifier = Create(Hang);
        using var stopping = new CancellationTokenSource();

        var task = notifier.SendAsync("text", stopping.Token);
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Empty(_logs.Entries);
    }

    private static async Task<HttpResponseMessage> Hang(HttpRequestMessage _, CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new UnreachableException();
    }

    private TelegramNotifier Create(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send,
        string token = "123:abc", TimeSpan? timeout = null) =>
        new(new HttpClient(new StubHandler(send)) { Timeout = timeout ?? Timeout.InfiniteTimeSpan },
            Options.Create(new TelegramOptions { BotToken = token, ChatId = "42" }),
            new LoggerFactory([_logs]).CreateLogger<TelegramNotifier>());
}
