using Secuvara.Domain.Events;

namespace Secuvara.Domain.Detection;

/// <summary>The events that satisfied a rule, oldest first.</summary>
internal sealed record Evidence(IReadOnlyList<Guid> EventIds, DateTimeOffset FirstEventAtUtc);

/// <summary>
/// The last few events of one source. Keeping only as many as a rule needs bounds the memory,
/// no matter how fast an attacker is.
/// </summary>
internal sealed class RecentEvents(int capacity)
{
    private readonly List<Entry> _entries = new(capacity);

    public DateTimeOffset LastAddedAt { get; private set; }

    public Evidence ToEvidence() => new([.. _entries.Select(entry => entry.Id)], _entries[0].OccurredAt);

    public void Add(SecurityEvent securityEvent, string? value = null)
    {
        if (_entries.Count == capacity)
        {
            _entries.RemoveAt(0);
        }

        _entries.Add(new Entry(securityEvent.Id, securityEvent.OccurredAtUtc, value));
        LastAddedAt = securityEvent.OccurredAtUtc;
    }

    /// <summary>Removes the events that were added with this value.</summary>
    public void Remove(string value) =>
        _entries.RemoveAll(entry => string.Equals(entry.Value, value, StringComparison.OrdinalIgnoreCase));

    // The distance counts in both directions, because clocks are sometimes set back.
    public bool IsFullWithin(TimeSpan window, DateTimeOffset now) =>
        _entries.Count == capacity && (now - _entries[0].OccurredAt).Duration() <= window;

    public void Clear() => _entries.Clear();

    private readonly record struct Entry(Guid Id, DateTimeOffset OccurredAt, string? Value);
}
