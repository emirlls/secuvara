namespace Secuvara.Domain.Sensors;

/// <summary>Decides whether a sensor can still be trusted to be watching.</summary>
public static class SensorHealth
{
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(30);

    public static SensorState Evaluate(TimeSpan? sinceLastHeartbeat) => sinceLastHeartbeat switch
    {
        null => SensorState.NeverConnected,
        var elapsed when elapsed <= GracePeriod => SensorState.Connected,
        _ => SensorState.Lost,
    };
}
