using System.Text;

namespace Pulse.Api.Users;

public static class HashPasswordCommand
{
    // Подсказки в stderr: в stdout только хеш, его можно забрать в переменную — HASH=$(dotnet run -- hash-password)
    public static int Run()
    {
        Console.Error.Write("Пароль: ");
        var password = ReadSecret();
        Console.Error.Write("Ещё раз: ");

        if (password != ReadSecret())
        {
            Console.Error.WriteLine("Пароли не совпадают");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            Console.Error.WriteLine("Пустой пароль");
            return 1;
        }

        Console.WriteLine(Passwords.Hash(password));
        return 0;
    }

    // Пароль не печатается на экране и не попадает в историю shell, как при echo ... | команда
    private static string ReadSecret()
    {
        if (Console.IsInputRedirected)
            return Console.ReadLine() ?? "";

        var secret = new StringBuilder();
        for (var key = Console.ReadKey(intercept: true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(intercept: true))
        {
            if (key.Key == ConsoleKey.Backspace)
                secret.Length = Math.Max(0, secret.Length - 1);
            else if (!char.IsControl(key.KeyChar))
                secret.Append(key.KeyChar);
        }

        Console.Error.WriteLine();
        return secret.ToString();
    }
}
