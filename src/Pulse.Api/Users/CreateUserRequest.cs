using System.Text.RegularExpressions;

namespace Pulse.Api.Users;

public partial record CreateUserRequest(string? Login, string? Password)
{
    public const int LoginMinLength = 3;
    public const int LoginMaxLength = 32;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        // Проверяем то, что ляжет в базу: после Trim и нижнего регистра
        if (!LoginPattern().IsMatch(User.NormalizeLogin(Login ?? "")))
            errors["login"] = [$"Логин от {LoginMinLength} до {LoginMaxLength} символов: латиница, цифры, точка, дефис, подчёркивание"];

        if (Password is null || Password.Length is < PasswordMinLength or > PasswordMaxLength)
            errors["password"] = [$"Пароль от {PasswordMinLength} до {PasswordMaxLength} символов"];

        return errors;
    }

    [GeneratedRegex(@"^[a-z0-9._-]{3,32}$")]
    private static partial Regex LoginPattern();
}
