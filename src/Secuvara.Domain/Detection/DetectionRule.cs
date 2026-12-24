namespace Secuvara.Domain.Detection;

public sealed record DetectionRule
{
    public required string Id { get; init; }

    public required int Version { get; init; }

    public required Severity Severity { get; init; }

    public required Confidence Confidence { get; init; }

    public required AttackStage Stage { get; init; }

    public required AttackOutcome Outcome { get; init; }

    public required RuleGrouping GroupBy { get; init; }

    /// <summary>Whether events without a source address are counted together instead of skipped.</summary>
    public bool AllowUnknownSource { get; init; }

    /// <summary>How long after its last event an alert still absorbs new ones.</summary>
    public required TimeSpan Cooldown { get; init; }

    public required RuleCondition Condition { get; init; }

    public IReadOnlyList<string> MitreTechniques { get; init; } = [];

    public DetectionRule WithThreshold(RuleThreshold threshold) => this with { Condition = Condition.WithThreshold(threshold) };
}

public enum RuleGrouping
{
    Source,
    Host,

    /// <summary>The account that acted, or the host when it is not known.</summary>
    Account,
}
