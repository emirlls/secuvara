using Secuvara.Domain.Events;

namespace Secuvara.Domain.Detection;

/// <summary>
/// Applies the rules to the events of one sensor, one at a time. Every sensor has an engine of its
/// own, so that one in the wrong hands cannot hide what the others see. Not safe for concurrent use.
/// </summary>
public sealed class DetectionEngine
{
    private const int DefaultMaxTrackedSources = 20_000;

    private readonly (DetectionRule Rule, RuleEvaluator Evaluator)[] _rules;
    private readonly ILookup<string, ExceptionMatcher> _exceptions;
    private readonly Dictionary<(string RuleId, string GroupKey), Alert> _activeAlerts = [];
    private readonly int _maxTrackedSources;

    /// <param name="rules">The rules that are turned on.</param>
    /// <param name="exceptions">What not to report.</param>
    /// <param name="maxTrackedSources">Limits the memory that a flood of sources can take.</param>
    /// <param name="isListed">Whether an address is on a threat list. By default, none is.</param>
    public DetectionEngine(
        IEnumerable<DetectionRule> rules,
        IEnumerable<RuleException>? exceptions = null,
        int maxTrackedSources = DefaultMaxTrackedSources,
        Predicate<string?>? isListed = null)
    {
        _exceptions = (exceptions ?? []).ToLookup(
            exception => exception.RuleId, exception => new ExceptionMatcher(exception));
        _maxTrackedSources = maxTrackedSources;
        _rules = [.. rules.Select(rule => (rule, new RuleEvaluator(rule, maxTrackedSources, isListed ?? (_ => false))))];
    }

    /// <summary>Rebuilds the memory of the engine after a restart, without raising alerts.</summary>
    public void Restore(IEnumerable<SecurityEvent> events, IEnumerable<Alert> alerts)
    {
        foreach (var securityEvent in events)
        {
            foreach (var (rule, evaluator) in _rules)
            {
                Observe(rule, evaluator, securityEvent);
            }
        }

        foreach (var alert in alerts.OrderBy(alert => alert.LastEventAtUtc))
        {
            _activeAlerts[(alert.RuleId, alert.GroupKey)] = alert;
        }
    }

    /// <summary>
    /// Teaches the novelty rules the sources that an account is already known to use, without raising
    /// alerts, so that only a later, unfamiliar source is reported.
    /// </summary>
    public void LearnSources(IEnumerable<SecurityEvent> logins)
    {
        foreach (var securityEvent in logins)
        {
            foreach (var (rule, evaluator) in _rules)
            {
                if (rule.Condition is NoveltyCondition && GroupKey(rule, securityEvent) is { } key)
                {
                    evaluator.Observe(key, securityEvent);
                }
            }
        }
    }

    public IReadOnlyList<DetectionResult> Process(SecurityEvent securityEvent)
    {
        List<DetectionResult> detections = [];

        foreach (var (rule, evaluator) in _rules)
        {
            if (Observe(rule, evaluator, securityEvent) is var (key, evidence))
            {
                detections.Add(Report(rule, key, securityEvent, evidence));
            }
        }

        return detections;
    }

    /// <summary>Returns the evidence and whom it is about when the rule is satisfied.</summary>
    private (string Key, Evidence Evidence)? Observe(
        DetectionRule rule, RuleEvaluator evaluator, SecurityEvent securityEvent) =>
        GroupKey(rule, securityEvent) is { } key
        && !_exceptions[rule.Id].Any(exception => exception.Covers(securityEvent))
        && evaluator.Observe(key, securityEvent) is { } evidence
            ? (key, evidence)
            : null;

    private DetectionResult Report(DetectionRule rule, string key, SecurityEvent trigger, Evidence evidence)
    {
        if (_activeAlerts.TryGetValue((rule.Id, key), out var active)
            && (trigger.OccurredAtUtc - active.LastEventAtUtc).Duration() <= rule.Cooldown)
        {
            active.Extend(trigger, isEvidence: rule.Condition is MatchCondition or ListedCondition);
            return new DetectionResult(active, IsNew: false);
        }

        if (_activeAlerts.Count >= _maxTrackedSources)
        {
            ForgetExpiredAlerts(trigger.OccurredAtUtc);
        }

        var alert = Alert.Raise(rule, key, trigger, evidence);
        _activeAlerts[(rule.Id, key)] = alert;
        return new DetectionResult(alert, IsNew: true);
    }

    private void ForgetExpiredAlerts(DateTimeOffset now)
    {
        foreach (var (rule, _) in _rules)
        {
            foreach (var (key, alert) in _activeAlerts)
            {
                if (key.RuleId == rule.Id && (now - alert.LastEventAtUtc).Duration() > rule.Cooldown)
                {
                    _activeAlerts.Remove(key);
                }
            }
        }
    }

    private static string? GroupKey(DetectionRule rule, SecurityEvent securityEvent) => rule.GroupBy switch
    {
        RuleGrouping.Host => $"host:{securityEvent.Host}",
        RuleGrouping.Account => EventLinks.Account(securityEvent) ?? $"host:{securityEvent.Host}",
        _ => EventLinks.Address(securityEvent) ?? UnknownSource(rule, securityEvent),
    };

    private static string? UnknownSource(DetectionRule rule, SecurityEvent securityEvent) =>
        rule.AllowUnknownSource ? $"unknown:{securityEvent.Host}" : null;
}

/// <summary>An alert that was raised or, when not new, extended.</summary>
public sealed record DetectionResult(Alert Alert, bool IsNew);
