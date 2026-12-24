using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <summary>
/// Knows every machine that is watched. Kept in memory, because it is asked on every connection
/// and every message. Safe for concurrent use.
/// </summary>
public sealed class SensorDirectory(SensorMonitor monitor)
{
    private volatile IReadOnlyList<JoinedSensor> _joined = [];

    /// <summary>The name of this machine, which no other sensor may use.</summary>
    public static string LocalName => Environment.MachineName;

    /// <summary>The sensors on other machines.</summary>
    public IReadOnlyList<JoinedSensor> Joined => _joined;

    public JoinedSensor? Find(string fingerprint) =>
        _joined.FirstOrDefault(sensor => sensor.Fingerprint == fingerprint);

    /// <summary>Returns null for a sensor that was revoked.</summary>
    public string? FindName(long id) =>
        id == JoinedSensor.LocalId ? LocalName : _joined.FirstOrDefault(sensor => sensor.Id == id)?.Name;

    /// <summary>Returns null when there is no such machine.</summary>
    public long? FindId(string name) => IsSameName(name, LocalName)
        ? JoinedSensor.LocalId
        : _joined.FirstOrDefault(sensor => IsSameName(sensor.Name, name))?.Id;

    /// <summary>Returns this machine first, then the others by name.</summary>
    public IReadOnlyList<WatchedMachine> GetMachines() =>
    [
        new(JoinedSensor.LocalId, LocalName, JoinedAtUtc: null, monitor.GetStatus(JoinedSensor.LocalId)),
        .. _joined.OrderBy(sensor => sensor.Name, StringComparer.OrdinalIgnoreCase)
            .Select(sensor => new WatchedMachine(
                sensor.Id, sensor.Name, sensor.JoinedAtUtc, monitor.GetStatus(sensor.Id))),
    ];

    internal void Replace(IReadOnlyList<JoinedSensor> joined) => _joined = joined;

    private static bool IsSameName(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}

/// <param name="Id">Identifies its sensor.</param>
/// <param name="Name">What it is called everywhere.</param>
/// <param name="JoinedAtUtc">Null for the machine of the server.</param>
/// <param name="Status">What is known about its sensor.</param>
public sealed record WatchedMachine(long Id, string Name, DateTimeOffset? JoinedAtUtc, SensorStatus Status)
{
    public bool IsLocal => Id == JoinedSensor.LocalId;
}
