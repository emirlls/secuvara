namespace Secuvara.Domain.Events;

/// <summary>Something that happened on a watched machine, in the same shape for every source.</summary>
public sealed record SecurityEvent
{
    public required Guid Id { get; init; }

    /// <summary>Who reported it, see <see cref="Sensors.JoinedSensor"/>.</summary>
    public long SensorId { get; init; }

    public required string Type { get; init; }

    public required DateTimeOffset OccurredAtUtc { get; init; }

    public required DateTimeOffset ObservedAtUtc { get; init; }

    /// <summary>The log the event was read from.</summary>
    public required string Source { get; init; }

    /// <summary>Identifies the record within <see cref="Source"/>.</summary>
    public required string SourceRef { get; init; }

    public required string Host { get; init; }

    public string? SourceIp { get; init; }

    /// <summary>
    /// The account that acted. For failed logins this is only a name that somebody typed, and
    /// attackers choose that text.
    /// </summary>
    public string? User { get; init; }

    /// <summary>
    /// What was aimed at, such as the path of a web request, a port or a new account, or the hardware
    /// that an address moved to.
    /// </summary>
    public string? Target { get; init; }

    /// <summary>The file the event is about, as the source knows it: a path on the disk or in an address.</summary>
    public string? File { get; init; }

    public string? Excerpt { get; init; }
}
