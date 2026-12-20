namespace Pulse.Api.Notifications;

public record TelegramSettingsResponse(bool HasBotToken, string? ChatId);
