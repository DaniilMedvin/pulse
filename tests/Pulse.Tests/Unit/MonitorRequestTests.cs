using Pulse.Api.Monitors;

namespace Pulse.Tests.Unit;

public class MonitorRequestTests
{
    private static readonly MonitorRequest Valid = new("Rampa", "https://example.com", 60);

    [Fact]
    public void Valid_request_has_no_errors() => Assert.Empty(Valid.Validate());

    [Theory]
    [InlineData(MonitorRequest.MinIntervalSeconds, true)]
    [InlineData(MonitorRequest.MinIntervalSeconds - 1, false)]
    [InlineData(MonitorRequest.MaxIntervalSeconds, true)]
    [InlineData(MonitorRequest.MaxIntervalSeconds + 1, false)]
    public void Interval_bounds(int seconds, bool valid) =>
        AssertField(Valid with { IntervalSeconds = seconds }, "intervalSeconds", valid);

    [Theory]
    [InlineData(MonitorRequest.MinStatus, true)]
    [InlineData(MonitorRequest.MinStatus - 1, false)]
    [InlineData(MonitorRequest.MaxStatus, true)]
    [InlineData(MonitorRequest.MaxStatus + 1, false)]
    public void Expected_status_bounds(int status, bool valid) =>
        AssertField(Valid with { ExpectedStatus = status }, "expectedStatus", valid);

    [Theory]
    [InlineData("http://example.com", true)]
    [InlineData("https://example.com/path?q=1", true)]
    [InlineData("ftp://example.com", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("example.com", false)]
    [InlineData("/relative", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Url_must_be_absolute_http_or_https(string? url, bool valid) =>
        AssertField(Valid with { Url = url! }, "url", valid);

    [Fact]
    public void Url_length_bounds()
    {
        var prefix = "https://example.com/";
        var atLimit = prefix + new string('a', MonitorRequest.UrlMaxLength - prefix.Length);

        AssertField(Valid with { Url = atLimit }, "url", valid: true);
        AssertField(Valid with { Url = atLimit + "a" }, "url", valid: false);
    }

    [Theory]
    [InlineData(MonitorRequest.NameMaxLength, true)]
    [InlineData(MonitorRequest.NameMaxLength + 1, false)]
    public void Name_length_bounds(int length, bool valid) =>
        AssertField(Valid with { Name = new string('a', length) }, "name", valid);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Name_is_required(string? name) =>
        AssertField(Valid with { Name = name! }, "name", valid: false);

    private static void AssertField(MonitorRequest request, string field, bool valid)
    {
        var errors = request.Validate();
        Assert.Equal(!valid, errors.ContainsKey(field));
    }
}
