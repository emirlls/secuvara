namespace Secuvara.Domain.Detection;

public abstract record RuleCondition(TimeSpan Within);

/// <summary>Every event of a type is worth an alert.</summary>
public sealed record MatchCondition(string EventType) : RuleCondition(TimeSpan.Zero);

/// <summary>Many events of a type, or events for many different users, in a short time.</summary>
public sealed record ThresholdCondition(string EventType, int Count, TimeSpan Within, bool DistinctUsers)
    : RuleCondition(Within);

/// <summary>Many events of one type followed by a single event of another.</summary>
public sealed record SequenceCondition(string EventType, int Count, string FollowedBy, TimeSpan Within)
    : RuleCondition(Within);
