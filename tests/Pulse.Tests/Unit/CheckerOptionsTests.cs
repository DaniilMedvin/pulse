using System.ComponentModel.DataAnnotations;
using Pulse.Api.Checks;
using Pulse.Api.Monitors;

namespace Pulse.Tests.Unit;

public class CheckerOptionsTests
{
    private static CheckerOptions Valid() => new()
    {
        TickSeconds = 10,
        TimeoutSeconds = 10,
        MaxParallelism = 10,
        RetentionDays = 30,
        UserAgent = "Pulse/1.0",
    };

    [Fact]
    public void Valid_options_pass() => AssertValid(Valid(), true);

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(MonitorRequest.MinIntervalSeconds, true)]
    [InlineData(MonitorRequest.MinIntervalSeconds + 1, false)]
    public void Tick_bounds(int seconds, bool valid)
    {
        var options = Valid();
        options.TickSeconds = seconds;
        AssertValid(options, valid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(CheckerOptions.MaxTimeoutSeconds, true)]
    [InlineData(CheckerOptions.MaxTimeoutSeconds + 1, false)]
    public void Timeout_bounds(int seconds, bool valid)
    {
        var options = Valid();
        options.TimeoutSeconds = seconds;
        AssertValid(options, valid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(CheckerOptions.MaxParallelismLimit, true)]
    [InlineData(CheckerOptions.MaxParallelismLimit + 1, false)]
    public void Parallelism_bounds(int parallelism, bool valid)
    {
        var options = Valid();
        options.MaxParallelism = parallelism;
        AssertValid(options, valid);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(CheckerOptions.MaxRetentionDays, true)]
    [InlineData(CheckerOptions.MaxRetentionDays + 1, false)]
    public void Retention_bounds(int days, bool valid)
    {
        var options = Valid();
        options.RetentionDays = days;
        AssertValid(options, valid);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("P", true)]
    public void User_agent_required(string userAgent, bool valid)
    {
        var options = Valid();
        options.UserAgent = userAgent;
        AssertValid(options, valid);
    }

    private static void AssertValid(CheckerOptions options, bool valid) =>
        Assert.Equal(valid, Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true));
}
