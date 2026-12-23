using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <summary>Notices when Secuvara goes blind. Not safe for concurrent use.</summary>
public sealed class VisibilityCheck(SensorMonitor monitor, TimeProvider timeProvider)
{
    /// <summary>How long the sensor may take to connect after the server started.</summary>
    public static readonly TimeSpan StartupGracePeriod = TimeSpan.FromMinutes(5);

    private readonly long _startedAt = timeProvider.GetTimestamp();
    private readonly HashSet<string> _reported = [];

    /// <summary>Returns problems that have not been reported yet, as text for the evidence.</summary>
    public IReadOnlyList<string> FindNewProblems()
    {
        var problems = FindProblems(monitor.GetStatus()).ToList();

        // Forgetting solved problems means they are reported again if they come back.
        _reported.IntersectWith(problems);

        return [.. problems.Except(_reported)];
    }

    public void MarkReported(IEnumerable<string> problems) => _reported.UnionWith(problems);

    private IEnumerable<string> FindProblems(SensorStatus status) => status.State switch
    {
        SensorState.Lost => ["Sensor: ConnectionLost"],
        SensorState.Connected => status.Sources
            .Where(source => source.IsBlind)
            .Select(source => $"Source {source.Name}: {source.State}"),
        SensorState.NeverConnected when timeProvider.GetElapsedTime(_startedAt) > StartupGracePeriod => ["Sensor: NeverConnected"],
        _ => [],
    };
}
