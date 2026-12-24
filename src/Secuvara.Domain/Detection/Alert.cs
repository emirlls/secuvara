using Secuvara.Domain.Events;

namespace Secuvara.Domain.Detection;

/// <summary>A rule that was satisfied, together with the events that satisfied it.</summary>
public sealed class Alert
{
    /// <summary>How many events of a rule that matches single events are kept as evidence.</summary>
    private const int MaxEvidence = 20;

    private Alert()
    {
    }

    public Guid Id { get; private set; }

    public long IncidentId { get; internal set; }

    /// <summary>The sensor whose events satisfied the rule.</summary>
    public long SensorId { get; private set; }

    public string RuleId { get; private set; } = null!;

    public int RuleVersion { get; private set; }

    public Severity Severity { get; private set; }

    public Confidence Confidence { get; private set; }

    public AttackStage Stage { get; private set; }

    public AttackOutcome Outcome { get; private set; }

    /// <summary>What the rule grouped by: an address, or a host.</summary>
    public string GroupKey { get; private set; } = null!;

    public string? SourceIp { get; private set; }

    public string Host { get; private set; } = null!;

    public DateTimeOffset FirstEventAtUtc { get; private set; }

    public DateTimeOffset LastEventAtUtc { get; private set; }

    /// <summary>All events counted so far. <see cref="EvidenceIds"/> does not grow without end.</summary>
    public int EventCount { get; private set; }

    public IReadOnlyList<Guid> EvidenceIds { get; private set; } = [];

    /// <summary>What connects this alert to others, see <see cref="EventLinks"/>.</summary>
    public IReadOnlyList<string> Links { get; private set; } = [];

    internal static Alert Raise(
        DetectionRule rule, string groupKey, SecurityEvent trigger, Evidence evidence) => new()
        {
            Id = Guid.CreateVersion7(),
            SensorId = trigger.SensorId,
            RuleId = rule.Id,
            RuleVersion = rule.Version,
            Severity = rule.Severity,
            Confidence = rule.Confidence,
            Stage = rule.Stage,
            Outcome = rule.Outcome,
            GroupKey = groupKey,
            SourceIp = trigger.SourceIp,
            Host = trigger.Host,
            FirstEventAtUtc = evidence.FirstEventAtUtc,
            LastEventAtUtc = trigger.OccurredAtUtc,
            EventCount = evidence.EventIds.Count,
            EvidenceIds = evidence.EventIds,
            Links = rule.GroupBy == RuleGrouping.Source && trigger.SourceIp is not null
                ? EventLinks.Of(trigger)
                : [.. EventLinks.Of(trigger).Prepend(groupKey).Distinct()],
        };

    /// <param name="securityEvent">The event to add.</param>
    /// <param name="isEvidence">Whether it says something new, instead of being one more of many.</param>
    internal void Extend(SecurityEvent securityEvent, bool isEvidence)
    {
        EventCount++;

        if (isEvidence && EvidenceIds.Count < MaxEvidence)
        {
            EvidenceIds = [.. EvidenceIds, securityEvent.Id];
            Links = [.. Links.Union(EventLinks.Of(securityEvent))];
        }

        if (securityEvent.OccurredAtUtc > LastEventAtUtc)
        {
            LastEventAtUtc = securityEvent.OccurredAtUtc;
        }
    }
}
