namespace Secuvara.Application.Access;

/// <summary>Who does something, for the audit log.</summary>
public sealed record Actor(string Name)
{
    private const string RulePrefix = "rule:";

    public static Actor Anonymous { get; } = new("-");

    /// <summary>Somebody with access to the machine, when it is not known who.</summary>
    public static Actor Machine { get; } = new("cli");

    /// <summary>An administrator of the machine who uses the command line.</summary>
    public static Actor FromCommandLine(string systemUser) => new($"cli:{systemUser}");

    /// <summary>A rule whose alert led to something without a person. No user can have such a name.</summary>
    public static Actor FromRule(string ruleId) => new(RulePrefix + ruleId);

    /// <summary>Whether the name is that of a rule.</summary>
    public static bool IsRule(string name) => name.StartsWith(RulePrefix, StringComparison.Ordinal);
}
