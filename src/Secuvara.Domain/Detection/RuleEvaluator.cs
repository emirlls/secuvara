using System.Diagnostics;
using Secuvara.Domain.Events;

namespace Secuvara.Domain.Detection;

/// <summary>Remembers what one rule needs to know about each source.</summary>
internal sealed class RuleEvaluator(DetectionRule rule, int maxTrackedSources, Predicate<string?> isListed)
{
    private readonly Dictionary<string, RecentEvents> _recent = [];

    // The networks each account has been seen from, for a novelty rule.
    private readonly Dictionary<string, HashSet<string>> _sources = [];

    /// <summary>Returns the events that satisfy the rule, or nothing.</summary>
    public Evidence? Observe(string key, SecurityEvent securityEvent) => rule.Condition switch
    {
        MatchCondition match => match.EventType == securityEvent.Type
            ? new Evidence([securityEvent.Id], securityEvent.OccurredAtUtc)
            : null,
        ListedCondition listed => listed.EventType == securityEvent.Type && isListed(securityEvent.SourceIp)
            ? new Evidence([securityEvent.Id], securityEvent.OccurredAtUtc)
            : null,
        NoveltyCondition novelty => ObserveNovelty(novelty, key, securityEvent),
        ThresholdCondition threshold => ObserveThreshold(threshold, key, securityEvent),
        SequenceCondition sequence => ObserveSequence(sequence, key, securityEvent),
        _ => throw new UnreachableException(),
    };

    private Evidence? ObserveNovelty(NoveltyCondition condition, string key, SecurityEvent securityEvent)
    {
        if (securityEvent.Type != condition.EventType || SourceNetwork.Of(securityEvent.SourceIp) is not { } network)
        {
            return null;
        }

        if (!_sources.TryGetValue(key, out var known))
        {
            if (_sources.Count >= maxTrackedSources)
            {
                _sources.Remove(_sources.Keys.First());
            }

            _sources[key] = [network];
            return null;
        }

        // A source already seen, or the account's very first one, is only learned.
        return known.Add(network) && known.Count > 1
            ? new Evidence([securityEvent.Id], securityEvent.OccurredAtUtc)
            : null;
    }

    private Evidence? ObserveThreshold(ThresholdCondition condition, string key, SecurityEvent securityEvent)
    {
        if (securityEvent.Type != condition.EventType)
        {
            return null;
        }

        var value = condition.DistinctBy switch
        {
            EventField.User => securityEvent.User,
            EventField.Target => securityEvent.Target,
            _ => null,
        };

        if (condition.DistinctBy is not null && value is null)
        {
            return null;
        }

        var recent = Track(key, condition.Count);

        if (value is not null)
        {
            recent.Remove(value);
        }

        recent.Add(securityEvent, value);

        return recent.IsFullWithin(condition.Within, securityEvent.OccurredAtUtc) ? recent.ToEvidence() : null;
    }

    private Evidence? ObserveSequence(SequenceCondition condition, string key, SecurityEvent securityEvent)
    {
        if (securityEvent.Type == condition.EventType)
        {
            Track(key, condition.Count).Add(securityEvent);
            return null;
        }

        if (securityEvent.Type != condition.FollowedBy
            || !_recent.TryGetValue(key, out var recent)
            || !recent.IsFullWithin(condition.Within, securityEvent.OccurredAtUtc))
        {
            return null;
        }

        var preceding = recent.ToEvidence();
        recent.Clear();
        return preceding with { EventIds = [.. preceding.EventIds, securityEvent.Id] };
    }

    private RecentEvents Track(string key, int capacity)
    {
        if (_recent.TryGetValue(key, out var existing))
        {
            return existing;
        }

        if (_recent.Count >= maxTrackedSources)
        {
            ForgetOldest();
        }

        return _recent[key] = new RecentEvents(capacity);
    }

    // Forgetting a tenth at once keeps the cost of sorting rare.
    private void ForgetOldest()
    {
        var count = Math.Max(1, maxTrackedSources / 10);

        foreach (var (key, _) in _recent.OrderBy(pair => pair.Value.LastAddedAt).Take(count).ToList())
        {
            _recent.Remove(key);
        }
    }
}
