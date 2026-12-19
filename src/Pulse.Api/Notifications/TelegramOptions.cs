using System.ComponentModel.DataAnnotations;

namespace Pulse.Api.Notifications;

public class TelegramOptions : IValidatableObject
{
    public const string SectionName = "Telegram";

    public string BotToken { get; set; } = "";
    public string ChatId { get; set; } = "";

    public bool Enabled => !string.IsNullOrWhiteSpace(BotToken);

    // Пустой токен — уведомления выключены; токен без чата — опечатка в настройках, роняем старт
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && string.IsNullOrWhiteSpace(ChatId))
            yield return new ValidationResult("ChatId is required when BotToken is set", [nameof(ChatId)]);
    }
}
