using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Pulse.Api.Checks;

namespace Pulse.Tests.Unit;

public class SiteCheckerTests
{
    private const string Url = "https://example.com";
    private const int TimeoutSeconds = 5;

    private readonly FakeTimeProvider _time = new();

    [Fact]
    public async Task Expected_status_is_up_with_response_time()
    {
        var checker = Create((_, _) =>
        {
            _time.Advance(TimeSpan.FromMilliseconds(150));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });

        var result = await checker.CheckAsync(Url, 204, CancellationToken.None);

        Assert.Equal(new CheckResult(true, 204, 150, null), result);
    }

    [Fact]
    public async Task Other_status_is_down_with_code()
    {
        var checker = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        var result = await checker.CheckAsync(Url, 200, CancellationToken.None);

        Assert.Equal(new CheckResult(false, 500, 0, null), result);
    }

    [Fact]
    public async Task Timeout_is_down_and_fires_exactly_at_limit()
    {
        var checker = Create(Hang);

        var task = checker.CheckAsync(Url, 200, CancellationToken.None);
        _time.Advance(TimeSpan.FromSeconds(TimeoutSeconds) - TimeSpan.FromMilliseconds(1));
        Assert.False(task.IsCompleted);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        var result = await task;

        Assert.Equal(new CheckResult(false, null, TimeoutSeconds * 1000, $"Timeout after {TimeoutSeconds}s"), result);
    }

    [Fact]
    public async Task Connection_refused_is_down_with_error()
    {
        var checker = Create((_, _) => throw new HttpRequestException("Connection refused (example.com:443)",
            new SocketException((int)SocketError.ConnectionRefused)));

        var result = await checker.CheckAsync(Url, 200, CancellationToken.None);

        Assert.False(result.IsUp);
        Assert.Null(result.StatusCode);
        Assert.Equal("Connection refused (example.com:443)", result.Error);
    }

    [Fact]
    public async Task Outside_cancellation_is_rethrown_not_down()
    {
        var checker = Create(Hang);
        using var stopping = new CancellationTokenSource();

        var task = checker.CheckAsync(Url, 200, stopping.Token);
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    private static async Task<HttpResponseMessage> Hang(HttpRequestMessage _, CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new UnreachableException();
    }

    private SiteChecker Create(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new HttpClient(new StubHandler(send)) { Timeout = Timeout.InfiniteTimeSpan },
            _time,
            Options.Create(new CheckerOptions { TimeoutSeconds = TimeoutSeconds }));
}
