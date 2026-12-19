using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Pulse.Api.Notifications;

public class TelegramNotifier(HttpClient http, IOptions<TelegramOptions> options, ILogger<TelegramNotifier> logger)
{
    public async Task SendAsync(string text, CancellationToken ct)
    {
        var telegram = options.Value;
        if (!telegram.Enabled)
            return;

        try
        {
            // Полный адрес, не BaseAddress: «bot123:abc/…» Uri читает как абсолютный адрес со схемой «bot123»
            using var response = await http.PostAsJsonAsync($"https://api.telegram.org/bot{telegram.BotToken}/sendMessage",
                new { chat_id = telegram.ChatId, text, link_preview_options = new { is_disabled = true } }, ct);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("Telegram rejected message: {StatusCode} {Body}",
                    (int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        // Статус уже сохранён — сбой Telegram (сеть, таймаут) не должен ронять тик. Остановку приложения пробрасываем
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Telegram message was not sent");
        }
    }
}
