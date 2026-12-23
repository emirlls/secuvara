using Secuvara.Domain.Detection;

namespace Secuvara.Application.Detection;

public sealed class RuleCatalog(
    IReadOnlyList<DetectionRule> rules,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, RuleText>> textsByLanguage)
{
    private const string FallbackLanguage = "en";

    public IReadOnlyList<DetectionRule> Rules => rules;

    /// <summary>Falls back to English, and to the rule ID for rules that no longer exist.</summary>
    public RuleText Describe(string ruleId, string language)
    {
        var texts = textsByLanguage.GetValueOrDefault(language) ?? textsByLanguage[FallbackLanguage];
        return texts.GetValueOrDefault(ruleId) ?? new RuleText(ruleId, string.Empty, []);
    }

    public IReadOnlyList<string> MitreTechniques(string ruleId) =>
        rules.FirstOrDefault(rule => rule.Id == ruleId)?.MitreTechniques ?? [];
}
