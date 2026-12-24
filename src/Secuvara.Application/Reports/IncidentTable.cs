using Secuvara.Application.Detection;
using Secuvara.Application.Documents;
using Secuvara.Application.Incidents;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Reports;

internal static class IncidentTable
{
    public static Table Create(
        ReportTexts texts,
        RuleCatalog rules,
        IEnumerable<IncidentSummary> incidents,
        string language,
        DetailLevel detail,
        TimeZoneInfo zone)
    {
        var isTechnical = detail == DetailLevel.Technical;

        return new Table(
            [
                texts.Severity,
                texts.Incident,
                .. isTechnical ? [texts.Source, texts.Host] : Array.Empty<string>(),
                texts.LastSeen,
                texts.Status,
            ],
            [
                .. incidents.Select(IReadOnlyList<string> (summary) =>
                [
                    texts.Severities[summary.Incident.Severity],
                    $"{rules.Describe(summary.RuleIds[0], language).Title} (#{summary.Incident.Id})"
                        + (summary.Pentest is null ? string.Empty : $", {texts.AuthorizedTest}"),
                    .. isTechnical
                        ? [summary.Incident.SourceIp ?? texts.UnknownSource, summary.Incident.HostText]
                        : Array.Empty<string>(),
                    texts.FormatTime(summary.Incident.LastSeenAtUtc, zone),
                    texts.Statuses[summary.Incident.Status],
                ]),
            ]);
    }
}
