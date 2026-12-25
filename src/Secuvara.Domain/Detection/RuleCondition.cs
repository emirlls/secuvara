namespace Secuvara.Domain.Detection;

public abstract record RuleCondition(TimeSpan Within)
{
    /// <summary>What it takes for an alert, or null for a condition that does not count.</summary>
    public virtual RuleThreshold? Threshold => null;

    /// <summary>Returns the condition with another threshold. One that does not count stays the same.</summary>
    public virtual RuleCondition WithThreshold(RuleThreshold threshold) => this;
}

/// <summary>Every event of a type is worth an alert.</summary>
public sealed record MatchCondition(string EventType) : RuleCondition(TimeSpan.Zero);

/// <summary>
/// An event whose source is one that the account it belongs to has not been seen from before. The
/// first source of an account is only learned; a later, different one is worth an alert. The learning
/// window bounds how far back the account's earlier sources are remembered.
/// </summary>
public sealed record NoveltyCondition(string EventType, TimeSpan Learning) : RuleCondition(TimeSpan.Zero);

/// <summary>An event whose source is on a threat list. Without such a list, it is never satisfied.</summary>
public sealed record ListedCondition(string EventType) : RuleCondition(TimeSpan.Zero);

/// <summary>Many events of a type, or events that differ in one field, in a short time.</summary>
public sealed record ThresholdCondition(string EventType, int Count, TimeSpan Within, EventField? DistinctBy)
    : RuleCondition(Within)
{
    public override RuleThreshold Threshold => new(Count, (int)Within.TotalMinutes);

    public override RuleCondition WithThreshold(RuleThreshold threshold) =>
        this with { Count = threshold.Count, Within = TimeSpan.FromMinutes(threshold.Minutes) };
}

/// <summary>Many events of one type followed by a single event of another.</summary>
public sealed record SequenceCondition(string EventType, int Count, string FollowedBy, TimeSpan Within)
    : RuleCondition(Within)
{
    public override RuleThreshold Threshold => new(Count, (int)Within.TotalMinutes);

    public override RuleCondition WithThreshold(RuleThreshold threshold) =>
        this with { Count = threshold.Count, Within = TimeSpan.FromMinutes(threshold.Minutes) };
}

/// <summary>A field whose different values can be counted.</summary>
public enum EventField
{
    User,
    Target,
}
