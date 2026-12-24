using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Detection;

/// <summary>A log of one machine. Two machines have logs with the same name.</summary>
public sealed record EventSource(long SensorId, string Name)
{
    public static EventSource Local(string name) => new(JoinedSensor.LocalId, name);
}
