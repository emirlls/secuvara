using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Detection;

public sealed class RuleCatalog(
    IReadOnlyList<DetectionRule> rules,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, RuleText>> textsByLanguage)
{
    private const string FallbackLanguage = "en";

    public IReadOnlyList<DetectionRule> Rules => rules;

    /// <summary>Returns the rules that are turned on, with the thresholds that were chosen for them.</summary>
    public IReadOnlyList<DetectionRule> FindEnabled(PanelSettings settings) =>
        [.. rules.Where(rule => !settings.DisabledRules.Contains(rule.Id)).Select(rule => Adapt(rule, settings))];

    internal static DetectionRule Adapt(DetectionRule rule, PanelSettings settings) =>
        settings.RuleThresholds.TryGetValue(rule.Id, out var threshold) ? rule.WithThreshold(threshold) : rule;

    /// <summary>Falls back to English, and to the rule ID for rules that no longer exist.</summary>
    public RuleText Describe(string ruleId, string language)
    {
        var texts = textsByLanguage.GetValueOrDefault(language) ?? textsByLanguage[FallbackLanguage];
        return texts.GetValueOrDefault(ruleId) ?? new RuleText(ruleId, string.Empty, []);
    }

    public IReadOnlyList<string> MitreTechniques(string ruleId) =>
        rules.FirstOrDefault(rule => rule.Id == ruleId)?.MitreTechniques ?? [];

    /// <summary>Returns the IDs of the rules that look for a technique of MITRE ATT&amp;CK.</summary>
    public IReadOnlyList<string> FindByTechnique(string technique) =>
        [.. rules.Where(rule => rule.MitreTechniques.Contains(technique)).Select(rule => rule.Id)];
}
