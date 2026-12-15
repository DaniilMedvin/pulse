using Microsoft.Extensions.Options;

namespace Pulse.Api.Checks;

public class SiteChecker(HttpClient http, TimeProvider time, IOptions<CheckerOptions> options)
{
    public async Task<CheckResult> CheckAsync(string url, int expectedStatus, CancellationToken ct)
    {
        var timeoutSeconds = options.Value.TimeoutSeconds;
        // Таймаут на TimeProvider: в тестах срабатывает от FakeTimeProvider.Advance, без реального ожидания
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
        var start = time.GetTimestamp();

        try
        {
            // ResponseHeadersRead: нужен только код, тело не скачиваем
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, linked.Token);
            var code = (int)response.StatusCode;
            return new CheckResult(code == expectedStatus, code, ElapsedMs(start), null);
        }
        // Отмена снаружи — остановка приложения, а не «сайт упал»: пробрасываем
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new CheckResult(false, null, ElapsedMs(start), $"Timeout after {timeoutSeconds}s");
        }
        catch (HttpRequestException ex)
        {
            return new CheckResult(false, null, ElapsedMs(start), ex.Message);
        }
    }

    private int ElapsedMs(long start) => (int)time.GetElapsedTime(start).TotalMilliseconds;
}
