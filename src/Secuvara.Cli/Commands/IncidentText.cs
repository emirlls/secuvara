using Google.Protobuf.WellKnownTypes;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>Incidents as text for people.</summary>
internal static class IncidentText
{
    private const string Indent = "  ";

    public static string Describe(ListIncidentsReply reply)
    {
        if (reply.Incidents.Count == 0)
        {
            return Text.NoIncidents;
        }

        return Layout.Table([
            [Text.IncidentId, Text.Severity, Text.LastSeenLabel, Text.Source, Text.Incident],
            .. reply.Incidents.Select(incident => new[]
            {
                $"{incident.Id}",
                Describe(incident.Severity),
                LocalTime.Format(incident.LastSeenAt),
                Source(incident),
                incident.HasPentest ? $"{incident.Title} ({Text.AuthorizedTest})" : incident.Title,
            }),
        ]);
    }

    public static string Describe(IncidentDetails details)
    {
        var incident = details.Incident;
        var facts = Layout.Table([
            [Text.Severity, Describe(incident.Severity)],
            [Text.Outcome, Describe(incident.Outcome)],
            [Text.Source, Source(incident)],
            [Text.Host, string.Join(", ", incident.Hosts)],
            [Text.Period, Period(incident.FirstSeenAt, incident.LastSeenAt)],
            .. incident.HasPentest ? new[] { new[] { Text.AuthorizedTest, incident.Pentest } } : [],
        ]);

        return Layout.Lines([$"#{incident.Id}  {incident.Title}", "", facts, .. details.Alerts.SelectMany(alert => Describe(alert, isNamed: incident.Hosts.Count > 1)), .. Related(details)]);
    }

    private static IEnumerable<string> Describe(Alert alert, bool isNamed) =>
    [
        "",
        $"{alert.RuleId}  {alert.Title}{(isNamed ? $" ({alert.Host})" : string.Empty)}",
        $"{Indent}{LocalTime.Format(alert.FirstEventAt)}  {Describe(alert.Stage)}",
        $"{Indent}{Describe(alert.Severity)}, {Text.Confidence}: {Describe(alert.Confidence)}",
        $"{Indent}{alert.Description}",
        "",
        $"{Indent}{Text.Advice}",
        .. alert.Advice.Select(advice => $"{Indent}- {advice}"),
        "",
        $"{Indent}{Text.Evidence(alert.Evidence.Count, alert.EventCount)}",
        .. alert.Evidence.Select(e => $"{Indent}{LocalTime.Format(e.OccurredAt)}  {e.Excerpt}"),
    ];

    private static IEnumerable<string> Related(IncidentDetails details) => details.Related.Count == 0 ? [] :
    [
        "",
        Text.RelatedIncidents,
        .. details.Related.Select(incident => $"{Indent}#{incident.Id}  {incident.Title}"),
    ];

    private static string Period(Timestamp first, Timestamp last) =>
        first.Equals(last) ? LocalTime.Format(first) : $"{LocalTime.Format(first)} - {LocalTime.Format(last)}";

    private static string Source(Incident incident) => incident.HasSourceIp ? incident.SourceIp : Text.Unknown;

    public static string Describe(Severity severity) => severity switch
    {
        Severity.Low => Text.SeverityLow,
        Severity.Medium => Text.SeverityMedium,
        Severity.High => Text.SeverityHigh,
        Severity.Critical => Text.SeverityCritical,
        _ => Text.Unknown,
    };

    private static string Describe(Stage stage) => stage switch
    {
        Stage.None => Text.StageNone,
        Stage.Reconnaissance => Text.StageReconnaissance,
        Stage.AccessAttempt => Text.StageAccessAttempt,
        Stage.Access => Text.StageAccess,
        Stage.Persistence => Text.StagePersistence,
        Stage.Impact => Text.StageImpact,
        _ => Text.Unknown,
    };

    private static string Describe(Confidence confidence) => confidence switch
    {
        Confidence.Low => Text.ConfidenceLow,
        Confidence.Medium => Text.ConfidenceMedium,
        Confidence.High => Text.ConfidenceHigh,
        _ => Text.Unknown,
    };

    private static string Describe(Outcome outcome) => outcome switch
    {
        Outcome.Attempted => Text.OutcomeAttempted,
        Outcome.LikelySucceeded => Text.OutcomeLikelySucceeded,
        Outcome.Confirmed => Text.OutcomeConfirmed,
        _ => Text.Unknown,
    };
}
