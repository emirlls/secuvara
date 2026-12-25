using System.Collections.Concurrent;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <summary>Tracks the heartbeats of all sensors. Safe for concurrent use.</summary>
public sealed class SensorMonitor(TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<long, Heartbeat> _last = [];

    /// <param name="sensorId">Who is alive.</param>
    /// <param name="version">Its version.</param>
    /// <param name="sources">What it can read.</param>
    /// <param name="sentAt">What its clock says, if it told.</param>
    /// <param name="blocking">What it does about blocked addresses, if it told.</param>
    public void RecordHeartbeat(
        long sensorId,
        SoftwareVersion version,
        IReadOnlyList<SourceHealth> sources,
        DateTimeOffset? sentAt = null,
        SensorBlocking? blocking = null)
    {
        var now = timeProvider.GetUtcNow();
        _last[sensorId] = new Heartbeat(version, sources, now, timeProvider.GetTimestamp(), sentAt - now, blocking);
    }

    public SensorStatus GetStatus(long sensorId)
    {
        var last = _last.GetValueOrDefault(sensorId);

        // Elapsed time comes from the monotonic clock, so adjusting the system clock
        // neither hides a lost sensor nor reports a healthy one as lost.
        TimeSpan? sinceLast = last is null ? null : timeProvider.GetElapsedTime(last.Timestamp);

        return new SensorStatus(
            SensorHealth.Evaluate(sinceLast),
            last?.Version,
            last?.ReceivedAtUtc,
            last?.Sources ?? [],
            last?.ClockDifference ?? TimeSpan.Zero,
            last?.Blocking);
    }

    internal void Forget(long sensorId) => _last.TryRemove(sensorId, out _);

    private sealed record Heartbeat(
        SoftwareVersion Version,
        IReadOnlyList<SourceHealth> Sources,
        DateTimeOffset ReceivedAtUtc,
        long Timestamp,
        TimeSpan? ClockDifference,
        SensorBlocking? Blocking);
}
