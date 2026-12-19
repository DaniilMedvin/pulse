using Pulse.Api.Checks;
using Pulse.Api.Monitors;
using Pulse.Api.Notifications;

namespace Pulse.Tests.Unit;

public class StatusMessageTests
{
    private static readonly SiteMonitor Monitor = new() { Name = "Rampa", Url = "https://example.com", ExpectedStatus = 200 };

    [Fact]
    public void Down_by_code_shows_expected_code() =>
        Assert.Equal("🔴 Rampa упал\nhttps://example.com\nкод 503, ожидался 200, 120 мс",
            StatusMessage.Format(Monitor, new CheckResult(false, 503, 120, null), null));

    [Fact]
    public void Down_without_response_shows_error() =>
        Assert.Equal("🔴 Rampa упал\nhttps://example.com\nTimeout after 10s, 10000 мс",
            StatusMessage.Format(Monitor, new CheckResult(false, null, 10000, "Timeout after 10s"), null));

    [Fact]
    public void Up_shows_how_long_it_was_down() =>
        Assert.Equal("🟢 Rampa поднялся\nhttps://example.com\nкод 200, 80 мс\nлежал 5 мин",
            StatusMessage.Format(Monitor, new CheckResult(true, 200, 80, null), TimeSpan.FromMinutes(5)));

    [Fact]
    public void Up_without_down_since_omits_duration() =>
        Assert.Equal("🟢 Rampa поднялся\nhttps://example.com\nкод 200, 80 мс",
            StatusMessage.Format(Monitor, new CheckResult(true, 200, 80, null), null));

    [Theory]
    [InlineData("00:00:59", "59 с")]
    [InlineData("00:01:00", "1 мин")]
    [InlineData("00:59:59", "59 мин")]
    [InlineData("01:00:00", "1 ч 0 мин")]
    [InlineData("23:59:59", "23 ч 59 мин")]
    [InlineData("1.00:00:00", "1 д 0 ч")]
    [InlineData("40.05:30:00", "40 д 5 ч")]
    public void Duration_bounds(string duration, string expected) =>
        Assert.Equal(expected, StatusMessage.Duration(TimeSpan.Parse(duration)));
}
