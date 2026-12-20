namespace Pulse.Api.Monitors;

public class SiteMonitor
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public required string Name { get; set; }
    public required string Url { get; set; }
    public int IntervalSeconds { get; set; }
    public int ExpectedStatus { get; set; }
    public MonitorStatus LastStatus { get; set; } = MonitorStatus.Unknown;
    public DateTimeOffset? LastCheckedAt { get; set; }
    public DateTimeOffset? DownSince { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
