namespace Secuvara.Infrastructure.Rules;

/// <summary>A rule as it is written in YAML. Missing values stay null so that they can be reported.</summary>
internal sealed class RuleFile
{
    public string? Id { get; set; }

    public int? Version { get; set; }

    public string? Type { get; set; }

    public string? Event { get; set; }

    public string? FollowedBy { get; set; }

    public int? Count { get; set; }

    public bool DistinctUsers { get; set; }

    public string? Within { get; set; }

    public string? GroupBy { get; set; }

    public bool AllowUnknownSource { get; set; }

    public string? Cooldown { get; set; }

    public string? Severity { get; set; }

    public string? Confidence { get; set; }

    public string? Stage { get; set; }

    public string? Outcome { get; set; }

    public List<string> Mitre { get; set; } = [];
}
