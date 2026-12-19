using Pulse.Api.Status;

namespace Pulse.Tests.Unit;

public class UptimeTests
{
    [Fact]
    public void No_checks_is_null_not_division_by_zero() => Assert.Null(Uptime.Percent(0, 0));

    [Theory]
    [InlineData(1, 1, 100)]
    [InlineData(3, 3, 100)]
    [InlineData(0, 5, 0)]
    [InlineData(1, 2, 50)]
    [InlineData(2, 3, 66.66)]
    [InlineData(9999, 10000, 99.99)]
    [InlineData(99999, 100000, 99.99)]
    [InlineData(1, 100000, 0)]
    public void Percent_is_floored_to_hundredths(int up, int total, double expected) =>
        Assert.Equal(expected, Uptime.Percent(up, total));
}
