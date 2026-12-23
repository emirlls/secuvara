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

    public IEnumerable<SourceStatus> GetAll() =>
        _states.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new SourceStatus { Name = pair.Key, State = pair.Value });
}
