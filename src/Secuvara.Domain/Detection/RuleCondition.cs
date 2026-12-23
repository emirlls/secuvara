namespace Secuvara.Domain.Detection;

public abstract record RuleCondition(TimeSpan Within);

/// <summary>Every event of a type is worth an alert.</summary>
public sealed record MatchCondition(string EventType) : RuleCondition(TimeSpan.Zero);

/// <summary>Many events of a type, or events that differ in one field, in a short time.</summary>
public sealed record ThresholdCondition(string EventType, int Count, TimeSpan Within, EventField? DistinctBy)
    : RuleCondition(Within);

/// <summary>Many events of one type followed by a single event of another.</summary>
public sealed record SequenceCondition(string EventType, int Count, string FollowedBy, TimeSpan Within)
    : RuleCondition(Within);

/// <summary>A field whose different values can be counted.</summary>
public enum EventField
{
    User,
    Target,
}
