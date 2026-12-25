using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Reports;

/// <summary>What a notice says about an incident, in mails and chats alike. Never quotes a log.</summary>
internal static class IncidentFacts
{
    /// <summary>Says in one line how serious it is and what happened.</summary>
    public static string CreateTitle(ReportTexts texts, RuleCatalog rules, IncidentSummary summary, string language)
    {
        var title = $"{texts.Severities[summary.Incident.Severity]}: {rules.Describe(summary.RuleIds[0], language).Title}";
        return summary.Pentest is null ? title : $"{texts.AuthorizedTest}, {title}";
    }

    /// <summary>Returns names with their values. Those without a value are left out.</summary>
    public static IReadOnlyList<(string Name, string Value)> Create(
        ReportTexts texts, RuleCatalog rules, IncidentSummary summary, DetailLevel detail, TimeZoneInfo zone)
    {
        var incident = summary.Incident;
        List<(string Name, string Value)> facts =
        [
            (texts.Severity, texts.Severities[incident.Severity]),
            (texts.Outcome, texts.Outcomes[incident.Outcome]),
            (texts.Host, string.Join(", ", incident.Hosts)),
            (texts.FirstSeen, texts.FormatTime(incident.FirstSeenAtUtc, zone)),
            (texts.LastSeen, texts.FormatTime(incident.LastSeenAtUtc, zone)),
        ];

        if (summary.Pentest is { } pentest)
        {
            facts.Insert(0, (texts.AuthorizedTest, pentest.Name));
        }

        if (detail == DetailLevel.Technical)
        {
            facts.Add((texts.Source, incident.SourceIp ?? texts.UnknownSource));
            facts.Add((texts.Rules, string.Join(", ", summary.RuleIds)));
            facts.Add(("MITRE ATT&CK", string.Join(", ", summary.RuleIds.SelectMany(rules.MitreTechniques).Distinct())));
        }

        return [.. facts.Where(fact => fact.Value.Length > 0)];
    }
}
