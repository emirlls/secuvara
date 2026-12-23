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

        return Table([
            [Text.IncidentId, Text.Severity, Text.LastSeenLabel, Text.Source, Text.Incident],
            .. reply.Incidents.Select(incident => new[]
            {
                $"{incident.Id}",
                Describe(incident.Severity),
                LocalTime.Format(incident.LastSeenAt),
                Source(incident),
                incident.Title,
            }),
        ]);
    }

    public static string Describe(IncidentDetails details)
    {
        var incident = details.Incident;
        var facts = Table([
            [Text.Severity, Describe(incident.Severity)],
            [Text.Outcome, Describe(incident.Outcome)],
            [Text.Source, Source(incident)],
            [Text.Host, incident.Host],
            [Text.Period, Period(incident.FirstSeenAt, incident.LastSeenAt)],
        ]);

        return Lines([$"#{incident.Id}  {incident.Title}", "", facts, .. details.Alerts.SelectMany(Describe)]);
    }

    private static IEnumerable<string> Describe(Alert alert) =>
    [
        "",
        $"{alert.RuleId}  {alert.Title}",
        $"{Indent}{Describe(alert.Severity)}, {Text.Confidence}: {Describe(alert.Confidence)}",
        $"{Indent}{alert.Description}",
        "",
        $"{Indent}{Text.Advice}",
        .. alert.Advice.Select(advice => $"{Indent}- {advice}"),
        "",
        $"{Indent}{Text.Evidence(alert.Evidence.Count, alert.EventCount)}",
        .. alert.Evidence.Select(e => $"{Indent}{LocalTime.Format(e.OccurredAt)}  {e.Excerpt}"),
    ];

    private static string Lines(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);

    private static string Table(string[][] rows)
    {
        var widths = Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => row[column].Length)).ToList();

        return Lines(rows.Select(row => string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd()));
    }

    private static string Period(Timestamp first, Timestamp last) =>
        first.Equals(last) ? LocalTime.Format(first) : $"{LocalTime.Format(first)} - {LocalTime.Format(last)}";

    private static string Source(Incident incident) => incident.HasSourceIp ? incident.SourceIp : Text.Unknown;

    private static string Describe(Severity severity) => severity switch
    {
        Severity.Low => Text.SeverityLow,
        Severity.Medium => Text.SeverityMedium,
        Severity.High => Text.SeverityHigh,
        Severity.Critical => Text.SeverityCritical,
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
