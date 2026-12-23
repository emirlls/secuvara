using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Sensors;

public sealed class SensorHealthTests
{
    [Fact]
    public void A_sensor_without_a_heartbeat_has_never_connected() =>
        Assert.Equal(SensorState.NeverConnected, SensorHealth.Evaluate(sinceLastHeartbeat: null));

    [Fact]
    public void A_sensor_is_connected_until_the_grace_period_ends() =>
        Assert.Equal(SensorState.Connected, SensorHealth.Evaluate(SensorHealth.GracePeriod));

    [Fact]
    public void A_sensor_is_lost_once_the_grace_period_is_exceeded() =>
        Assert.Equal(
            SensorState.Lost,
            SensorHealth.Evaluate(SensorHealth.GracePeriod + TimeSpan.FromMilliseconds(1)));

    [Fact]
    public void One_missed_heartbeat_does_not_mark_the_sensor_as_lost() =>
        Assert.True(SensorHealth.GracePeriod > SensorHealth.HeartbeatInterval * 2);
}
