using System.ComponentModel.DataAnnotations;

namespace Pulse.Api.Users;

public class OwnerOptions : IValidatableObject
{
    public const string SectionName = "Owner";

    public string Login { get; set; } = "";
    public string PasswordHash { get; set; } = "";

    public bool Enabled => !string.IsNullOrWhiteSpace(Login);

    // Пусто — владельца не создаём. Половина настроек или пароль вместо хеша — опечатка: роняем старт, иначе владелец не войдёт никогда
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Enabled && !Passwords.IsWellFormed(PasswordHash))
            yield return new ValidationResult("PasswordHash must be a hash from 'dotnet run -- hash-password', not a password", [nameof(PasswordHash)]);

        if (!Enabled && !string.IsNullOrWhiteSpace(PasswordHash))
            yield return new ValidationResult("Login is required when PasswordHash is set", [nameof(Login)]);
    }
}
