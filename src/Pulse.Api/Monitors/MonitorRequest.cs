namespace Pulse.Api.Monitors;

public record MonitorRequest(string Name, string Url, int IntervalSeconds, int ExpectedStatus = 200)
{
    public const int NameMaxLength = 100;
    public const int UrlMaxLength = 2048;
    public const int MinIntervalSeconds = 10;
    public const int MaxIntervalSeconds = 86400;
    public const int MinStatus = 100;
    public const int MaxStatus = 599;

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        // JSON без поля даёт null, хотя тип не nullable
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > NameMaxLength)
            errors["name"] = [$"Имя обязательно, до {NameMaxLength} символов"];

        // Только http/https: иначе воркер пойдёт по file:// и другим схемам
        if (Url is null || Url.Length > UrlMaxLength
            || !Uri.TryCreate(Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            errors["url"] = [$"Абсолютный адрес http или https, до {UrlMaxLength} символов"];

        if (IntervalSeconds is < MinIntervalSeconds or > MaxIntervalSeconds)
            errors["intervalSeconds"] = [$"Интервал от {MinIntervalSeconds} до {MaxIntervalSeconds} секунд"];

        if (ExpectedStatus is < MinStatus or > MaxStatus)
            errors["expectedStatus"] = [$"Код ответа от {MinStatus} до {MaxStatus}"];

        return errors;
    }
}
