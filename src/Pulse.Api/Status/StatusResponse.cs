using Pulse.Api.Monitors;

namespace Pulse.Api.Status;

public record StatusResponse(DateTimeOffset GeneratedAt, IReadOnlyList<MonitorSummary> Monitors);

public record MonitorSummary(
    int Id,
    string Name,
    MonitorStatus Status,
    double? Uptime24h,
    double? Uptime7d,
    int? AvgResponseMs24h,
    IReadOnlyList<RecentCheck> LastChecks);

public record RecentCheck(DateTimeOffset CheckedAt, bool IsUp, int? StatusCode, int ResponseTimeMs);
