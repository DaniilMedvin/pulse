using Pulse.Api.Monitors;

namespace Pulse.Api.Notifications;

public static class StatusTransition
{
    // Unknown → Up молчит: после создания монитора или смены URL «поднялся» был бы ложным (D5)
    public static bool ShouldNotify(MonitorStatus from, MonitorStatus to) =>
        (from, to) is (not MonitorStatus.Down, MonitorStatus.Down) or (MonitorStatus.Down, MonitorStatus.Up);
}
