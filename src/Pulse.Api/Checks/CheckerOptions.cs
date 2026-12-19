using System.ComponentModel.DataAnnotations;
using Pulse.Api.Monitors;

namespace Pulse.Api.Checks;

public class CheckerOptions
{
    public const string SectionName = "Checker";
    public const int MaxTimeoutSeconds = 60;
    public const int MaxParallelismLimit = 100;
    public const int MaxRetentionDays = 3650;

    // Тик реже минимального интервала — монитор с интервалом 10 с проверялся бы позже срока
    [Range(1, MonitorRequest.MinIntervalSeconds)]
    public int TickSeconds { get; set; }

    [Range(1, MaxTimeoutSeconds)]
    public int TimeoutSeconds { get; set; }

    [Range(1, MaxParallelismLimit)]
    public int MaxParallelism { get; set; }

    [Range(1, MaxRetentionDays)]
    public int RetentionDays { get; set; }

    [Required]
    public string UserAgent { get; set; } = "";
}
