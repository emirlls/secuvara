using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <summary>Tracks the heartbeat of the local sensor. Safe for concurrent use.</summary>
public sealed class SensorMonitor(TimeProvider timeProvider)
{
    private volatile Heartbeat? _last;

    public void RecordHeartbeat(SoftwareVersion version, IReadOnlyList<SourceHealth> sources) =>
        _last = new Heartbeat(version, sources, timeProvider.GetUtcNow(), timeProvider.GetTimestamp());

    public SensorStatus GetStatus()
    {
        var last = _last;

        // Elapsed time comes from the monotonic clock, so adjusting the system clock
        // neither hides a lost sensor nor reports a healthy one as lost.
        TimeSpan? sinceLast = last is null ? null : timeProvider.GetElapsedTime(last.Timestamp);

        return new SensorStatus(SensorHealth.Evaluate(sinceLast), last?.Version, last?.ReceivedAtUtc, last?.Sources ?? []);
    }

    private sealed record Heartbeat(
        SoftwareVersion Version, IReadOnlyList<SourceHealth> Sources, DateTimeOffset ReceivedAtUtc, long Timestamp);
}
