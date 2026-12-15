namespace Pulse.Api.Monitors;

public record MonitorResponse(
    int Id,
    string Name,
    string Url,
    int IntervalSeconds,
    int ExpectedStatus,
    MonitorStatus LastStatus,
    DateTimeOffset? LastCheckedAt,
    DateTimeOffset CreatedAt)
{
    public static MonitorResponse From(SiteMonitor m) =>
        new(m.Id, m.Name, m.Url, m.IntervalSeconds, m.ExpectedStatus, m.LastStatus, m.LastCheckedAt, m.CreatedAt);
}
