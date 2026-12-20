using Microsoft.AspNetCore.Identity;

namespace Pulse.Api.Users;

public static class Passwords
{
    private static readonly PasswordHasher<User> Hasher = new();

    // Формат v3 по умолчанию: маркер 0x01, заголовок 12 байт, соль 16, ключ 32 — итого 61 байт
    private const int HashBytes = 61;
    private const byte FormatMarker = 0x01;

    public static string Hash(string password) => Hasher.HashPassword(null!, password);

    // Для входа с несуществующим логином: проверка против него занимает столько же, сколько против настоящего
    public static readonly string DummyHash = Hash(Guid.NewGuid().ToString());

    public static bool Verify(string hash, string password) =>
        IsWellFormed(hash) && Hasher.VerifyHashedPassword(null!, hash, password) != PasswordVerificationResult.Failed;

    public static bool IsWellFormed(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return false;

        var bytes = new byte[HashBytes + 1];
        return Convert.TryFromBase64String(hash, bytes, out var length)
            && length == HashBytes
            && bytes[0] == FormatMarker;
    }
}
