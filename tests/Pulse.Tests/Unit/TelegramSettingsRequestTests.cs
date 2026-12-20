using Pulse.Api.Notifications;

namespace Pulse.Tests.Unit;

public class TelegramSettingsRequestTests
{
    private const string Token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw";
    private static readonly TelegramSettingsRequest Valid = new(Token, "1303725777");

    [Fact]
    public void Valid_request_has_no_errors() => Assert.Empty(Valid.Validate());

    [Theory]
    [InlineData(Token, true)]
    [InlineData($" {Token} ", true)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("123456789:" + "aaaaaaaaaaaaaaaaaaaa", true)]
    [InlineData("123456789:" + "aaaaaaaaaaaaaaaaaaa", false)]
    [InlineData("AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw", false)]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5/../getMe", false)]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5?x=1", false)]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5#frag", false)]
    [InlineData("123456789:AAHdqTcvCH1vGWJxf SeofSAs0K5PAL", false)]
    public void Bot_token_format(string? token, bool valid) =>
        AssertField(Valid with { BotToken = token }, "botToken", valid);

    [Theory]
    [InlineData("1303725777", true)]
    [InlineData("-1001234567890", true)]
    [InlineData(" 42 ", true)]
    [InlineData("@my_channel", true)]
    [InlineData("@abcde", true)]
    [InlineData("@abcd", false)]
    [InlineData("@1channel", false)]
    [InlineData("12a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Chat_id_format(string? chatId, bool valid) =>
        AssertField(Valid with { ChatId = chatId }, "chatId", valid);

    private static void AssertField(TelegramSettingsRequest request, string field, bool valid) =>
        Assert.Equal(valid, !request.Validate().ContainsKey(field));
}
