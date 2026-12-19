using System.ComponentModel.DataAnnotations;
using Pulse.Api.Notifications;

namespace Pulse.Tests.Unit;

public class TelegramOptionsTests
{
    [Theory]
    [InlineData("", "", true, false)]
    [InlineData("   ", "", true, false)]
    [InlineData("123:abc", "42", true, true)]
    [InlineData("123:abc", "", false, true)]
    [InlineData("123:abc", "   ", false, true)]
    public void Token_requires_chat(string token, string chatId, bool valid, bool enabled)
    {
        var options = new TelegramOptions { BotToken = token, ChatId = chatId };

        Assert.Equal(valid, Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true));
        Assert.Equal(enabled, options.Enabled);
    }
}
