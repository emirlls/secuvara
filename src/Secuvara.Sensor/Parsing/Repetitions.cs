namespace Secuvara.Sensor.Parsing;

/// <summary>
/// Keeps a fact from being reported again and again. Otherwise a flood would fill the database with
/// copies of it. Not safe for concurrent use.
/// </summary>
internal sealed class Repetitions<T>(TimeProvider timeProvider)
    where T : notnull
{
    private const int MaxRemembered = 20_000;

    private static readonly TimeSpan s_repeatAfter = TimeSpan.FromMinutes(5);

    private readonly Dictionary<T, long> _reported = [];

    /// <summary>Returns whether the fact was not reported for a while, and remembers it.</summary>
    public bool IsNew(T fact)
    {
        if (_reported.TryGetValue(fact, out var last) && timeProvider.GetElapsedTime(last) < s_repeatAfter)
        {
            return false;
        }

        // Attackers can invent addresses. Forgetting only means that something is reported twice.
        if (_reported.Count >= MaxRemembered)
        {
            _reported.Clear();
        }

        _reported[fact] = timeProvider.GetTimestamp();
        return true;
    }
}
