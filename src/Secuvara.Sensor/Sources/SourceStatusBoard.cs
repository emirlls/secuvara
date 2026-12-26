using System.Collections.Concurrent;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Sources;

/// <summary>Collects the state of every source for the next heartbeat.</summary>
internal sealed class SourceStatusBoard
{
    private readonly ConcurrentDictionary<string, SourceState> _states = new();

    /// <summary>Returns whether the state is different from before.</summary>
    public bool Set(string source, SourceState state)
    {
        var changed = !_states.TryGetValue(source, out var previous) || previous != state;
        _states[source] = state;
        return changed;
    }

    // Without the copy, sorting fails when a source reports for the first time at that moment.
    public IEnumerable<SourceStatus> GetAll() =>
        _states.ToArray().OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new SourceStatus { Name = pair.Key, State = pair.Value });
}
