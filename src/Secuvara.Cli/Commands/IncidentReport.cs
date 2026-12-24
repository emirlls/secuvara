using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>Machine-readable incidents. Raise <see cref="CurrentSchemaVersion"/> on breaking changes.</summary>
internal static class IncidentReport
{
    private const int CurrentSchemaVersion = 1;

    public static string ToJson(ListIncidentsReply reply) =>
        Json.Write(new ListPart(CurrentSchemaVersion, reply.Incidents.Select(ToPart)));

    public static string ToJson(IncidentDetails details) =>
        Json.Write(new DetailsPart(
            CurrentSchemaVersion, ToPart(details.Incident), details.Alerts.Select(ToPart), details.Related.Select(ToPart)));

    private static IncidentPart ToPart(Incident incident) => new(
        incident.Id,
        incident.Title,
        Json.Name(incident.Severity),
        Json.Name(incident.Outcome),
        incident.HasSourceIp ? incident.SourceIp : null,
        incident.Host,
        incident.Hosts,
        incident.FirstSeenAt.ToDateTimeOffset(),
        incident.LastSeenAt.ToDateTimeOffset(),
        incident.HasPentest ? incident.Pentest : null);

    private static AlertPart ToPart(Alert alert) => new(
        alert.RuleId,
        alert.Host,
        alert.Title,
        alert.Description,
        alert.Advice,
        alert.MitreTechniques,
        Json.Name(alert.Stage),
        Json.Name(alert.Severity),
        Json.Name(alert.Confidence),
        alert.EventCount,
        alert.FirstEventAt.ToDateTimeOffset(),
        alert.LastEventAt.ToDateTimeOffset(),
        alert.Evidence.Select(evidence => new EvidencePart(
            evidence.OccurredAt.ToDateTimeOffset(),
            evidence.Source,
            evidence.SourceRef,
            evidence.HasUser ? evidence.User : null,
            evidence.HasExcerpt ? evidence.Excerpt : null)));

    private sealed record ListPart(int SchemaVersion, IEnumerable<IncidentPart> Incidents);

    private sealed record DetailsPart(int SchemaVersion, IncidentPart Incident, IEnumerable<AlertPart> Alerts, IEnumerable<IncidentPart> Related);

    private sealed record IncidentPart(
        long Id,
        string Title,
        string Severity,
        string Outcome,
        string? SourceIp,
        string Host,
        IEnumerable<string> Hosts,
        DateTimeOffset FirstSeenAtUtc,
        DateTimeOffset LastSeenAtUtc,
        string? Pentest);

    private sealed record AlertPart(
        string RuleId,
        string Host,
        string Title,
        string Description,
        IEnumerable<string> Advice,
        IEnumerable<string> MitreTechniques,
        string Stage,
        string Severity,
        string Confidence,
        int EventCount,
        DateTimeOffset FirstEventAtUtc,
        DateTimeOffset LastEventAtUtc,
        IEnumerable<EvidencePart> Evidence);

    private sealed record EvidencePart(
        DateTimeOffset OccurredAtUtc, string Source, string SourceRef, string? User, string? Excerpt);
}
