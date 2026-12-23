namespace Secuvara.Application.Detection;

/// <summary>Explains a rule to people, in one language.</summary>
public sealed record RuleText(string Title, string Description, IReadOnlyList<string> Advice);
