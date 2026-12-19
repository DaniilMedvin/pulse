using Pulse.Api.Checks;
using Pulse.Api.Monitors;

namespace Pulse.Api.Notifications;

public static class StatusMessage
{
    public static string Format(SiteMonitor monitor, CheckResult result, TimeSpan? downFor)
    {
        var title = result.IsUp ? $"🟢 {monitor.Name} поднялся" : $"🔴 {monitor.Name} упал";
        var outcome = result.StatusCode is not { } code ? result.Error
            : result.IsUp ? $"код {code}"
            : $"код {code}, ожидался {monitor.ExpectedStatus}";
        var text = $"{title}\n{monitor.Url}\n{outcome}, {result.ResponseTimeMs} мс";

        // downFor нет у монитора, упавшего до появления down_since — строку просто опускаем
        return result.IsUp && downFor is { } d ? $"{text}\nлежал {Duration(d)}" : text;
    }

    public static string Duration(TimeSpan d) =>
        d < TimeSpan.FromMinutes(1) ? $"{(int)d.TotalSeconds} с"
        : d < TimeSpan.FromHours(1) ? $"{d.Minutes} мин"
        : d < TimeSpan.FromDays(1) ? $"{d.Hours} ч {d.Minutes} мин"
        : $"{(int)d.TotalDays} д {d.Hours} ч";
}
