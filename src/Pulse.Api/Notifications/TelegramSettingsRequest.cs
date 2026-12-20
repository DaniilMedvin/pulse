using System.Text.RegularExpressions;

namespace Pulse.Api.Notifications;

public partial record TelegramSettingsRequest(string? BotToken, string? ChatId)
{
    public bool HasBotToken => !string.IsNullOrWhiteSpace(BotToken);

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        // Токен встаёт в путь запроса bot<токен>/sendMessage: «/», «?» или «..» подменили бы метод API — только формат Telegram
        if (HasBotToken && !BotTokenPattern().IsMatch(BotToken!.Trim()))
            errors["botToken"] = ["Токен от @BotFather: 123456789:AAH…"];

        if (ChatId is null || !ChatIdPattern().IsMatch(ChatId.Trim()))
            errors["chatId"] = ["Числовой chat_id (у групп с минусом) или @имя канала"];

        return errors;
    }

    [GeneratedRegex(@"^\d{1,20}:[A-Za-z0-9_-]{20,100}$")]
    private static partial Regex BotTokenPattern();

    [GeneratedRegex(@"^(-?\d{1,20}|@[A-Za-z][A-Za-z0-9_]{4,31})$")]
    private static partial Regex ChatIdPattern();
}
