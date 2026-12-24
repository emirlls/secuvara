using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <summary>Notices when Secuvara goes blind on a machine. Not safe for concurrent use.</summary>
public sealed class VisibilityCheck(SensorDirectory directory, TimeProvider timeProvider)
{
    /// <summary>How long a sensor may take to connect after the server started or after it joined.</summary>
    public static readonly TimeSpan StartupGracePeriod = TimeSpan.FromMinutes(5);

    private readonly long _startedAt = timeProvider.GetTimestamp();
    private readonly HashSet<VisibilityProblem> _reported = [];

    /// <summary>Returns problems that have not been reported yet.</summary>
    public IReadOnlyList<VisibilityProblem> FindNewProblems()
    {
        var problems = directory.GetMachines()
            .SelectMany(machine => FindProblems(machine).Select(text => new VisibilityProblem(machine.Name, text)))
            .ToList();

        // Forgetting solved problems means they are reported again if they come back.
        _reported.IntersectWith(problems);

        return [.. problems.Except(_reported)];
    }

    public void MarkReported(IEnumerable<VisibilityProblem> problems) => _reported.UnionWith(problems);

    private IEnumerable<string> FindProblems(WatchedMachine machine) => machine.Status.State switch
    {
        SensorState.Lost => ["Sensor: ConnectionLost"],
        SensorState.Connected => machine.Status.Sources
            .Where(source => source.IsBlind)
            .Select(source => $"Source {source.Name}: {source.State}"),
        SensorState.NeverConnected when IsOverdue(machine) => ["Sensor: NeverConnected"],
        _ => [],
    };

    private bool IsOverdue(WatchedMachine machine) =>
        timeProvider.GetElapsedTime(_startedAt) > StartupGracePeriod
        && (machine.JoinedAtUtc is not { } joinedAt || timeProvider.GetUtcNow() - joinedAt > StartupGracePeriod);
}

/// <param name="Host">The machine that nobody watches.</param>
/// <param name="Text">What is wrong, for the evidence.</param>
public sealed record VisibilityProblem(string Host, string Text);
