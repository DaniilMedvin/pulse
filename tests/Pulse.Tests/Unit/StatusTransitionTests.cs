using Pulse.Api.Monitors;
using Pulse.Api.Notifications;

namespace Pulse.Tests.Unit;

public class StatusTransitionTests
{
    [Theory]
    [InlineData(MonitorStatus.Unknown, MonitorStatus.Down, true)]
    [InlineData(MonitorStatus.Up, MonitorStatus.Down, true)]
    [InlineData(MonitorStatus.Down, MonitorStatus.Up, true)]
    [InlineData(MonitorStatus.Unknown, MonitorStatus.Up, false)]
    [InlineData(MonitorStatus.Up, MonitorStatus.Up, false)]
    [InlineData(MonitorStatus.Down, MonitorStatus.Down, false)]
    [InlineData(MonitorStatus.Unknown, MonitorStatus.Unknown, false)]
    [InlineData(MonitorStatus.Up, MonitorStatus.Unknown, false)]
    [InlineData(MonitorStatus.Down, MonitorStatus.Unknown, false)]
    public void Notifies_only_on_real_change(MonitorStatus from, MonitorStatus to, bool expected) =>
        Assert.Equal(expected, StatusTransition.ShouldNotify(from, to));
}
