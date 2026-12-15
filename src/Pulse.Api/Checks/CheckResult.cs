namespace Pulse.Api.Checks;

public record CheckResult(bool IsUp, int? StatusCode, int ResponseTimeMs, string? Error);
