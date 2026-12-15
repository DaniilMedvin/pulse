namespace Pulse.Api.Checks;

public class Check
{
    public long Id { get; set; }
    public int MonitorId { get; set; }
    public DateTimeOffset CheckedAt { get; set; }
    public bool IsUp { get; set; }
    public int? StatusCode { get; set; }
    public int ResponseTimeMs { get; set; }
    public string? Error { get; set; }
}
