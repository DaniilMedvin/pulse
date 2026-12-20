namespace Pulse.Api.Users;

public class User
{
    public int Id { get; set; }
    public required string Login { get; set; }
    public required string PasswordHash { get; set; }
    public bool IsOwner { get; set; }
    public string? TelegramBotToken { get; set; }
    public string? TelegramChatId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    // Один способ записи логина везде — при создании и при входе: иначе «Admin» и «admin» — два разных пользователя
    public static string NormalizeLogin(string login) => login.Trim().ToLowerInvariant();
}
