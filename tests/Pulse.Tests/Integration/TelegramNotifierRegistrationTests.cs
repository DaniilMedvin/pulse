using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pulse.Api.Notifications;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class TelegramNotifierRegistrationTests(ApiFactory factory)
{
    private const string Token = "123456:secret-token";

    [Fact]
    public async Task Registered_notifier_posts_to_telegram_without_token_in_logs()
    {
        Uri? sentTo = null;
        var stub = new StubHandler((request, _) =>
        {
            sentTo = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var logs = new ListLoggerProvider();
        using var app = factory.WithWebHostBuilder(b => b
            .ConfigureLogging(l => l.AddProvider(logs))
            .ConfigureServices(services =>
                services.AddHttpClient<TelegramNotifier>().ConfigurePrimaryHttpMessageHandler(() => stub)));

        await app.Services.GetRequiredService<TelegramNotifier>().SendAsync(Token, "42", "text", CancellationToken.None);

        Assert.Equal($"https://api.telegram.org/bot{Token}/sendMessage", sentTo!.ToString());
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains(Token));
        var http = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(TelegramNotifier));
        Assert.Equal(TimeSpan.FromSeconds(10), http.Timeout);
    }
}
