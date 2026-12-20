using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Pulse.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class OptionsStartupTests(ApiFactory factory)
{
    [Fact]
    public void Invalid_checker_options_fail_startup()
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("Checker:TimeoutSeconds", "0"));

        var ex = Assert.Throws<OptionsValidationException>(() => broken.CreateClient());
        Assert.Contains("TimeoutSeconds", ex.Message);
    }

    [Fact]
    public void Telegram_token_without_chat_fails_startup()
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("Telegram:BotToken", "123:abc"));

        var ex = Assert.Throws<OptionsValidationException>(() => broken.CreateClient());
        Assert.Contains("ChatId", ex.Message);
    }

    [Fact]
    public void Zero_login_attempts_fail_startup()
    {
        using var broken = factory.WithWebHostBuilder(b => b.UseSetting("Auth:LoginAttemptsPerMinute", "0"));

        var ex = Assert.Throws<OptionsValidationException>(() => broken.CreateClient());
        Assert.Contains("LoginAttemptsPerMinute", ex.Message);
    }
}
