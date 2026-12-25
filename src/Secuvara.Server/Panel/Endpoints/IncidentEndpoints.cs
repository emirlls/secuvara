using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Threats;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Testing;

namespace Secuvara.Server.Panel.Endpoints;

internal static class IncidentEndpoints
{
    private const int PageSize = 25;
    private const int MaxPage = 10_000;
    private const int MaxRecentAlerts = 100;

    public static void MapIncidents(this IEndpointRouteBuilder api)
    {
        api.MapGet("/incidents", ListAsync).Require(Permission.ViewIncidents);
        api.MapGet("/incidents/assignees", ListAssigneesAsync).Require(Permission.HandleIncidents);
        api.MapGet("/alerts", ListAlertsAsync).Require(Permission.ViewIncidents);
        api.MapGet("/incidents/{id:long}", GetAsync).Require(Permission.ViewIncidents);
        api.MapPost("/incidents/{id:long}/alerts/{alertId:guid}/separate", SeparateAsync)
            .Require(Permission.HandleIncidents);
        api.MapPost("/incidents/{id:long}/activities", AddActivityAsync).Require(Permission.HandleIncidents);
    }

    public static IncidentRow ToRow(IncidentSummary summary, RuleCatalog rules, string language) => ToRow(
        summary.Incident, rules.Describe(summary.RuleIds[0], language).Title, summary.Pentest);

    private static async Task<IResult> ListAsync(
        HttpContext context,
        IIncidentReader incidents,
        RuleCatalog rules,
        CancellationToken cancellationToken,
        bool open = true,
        bool mine = false,
        string minimumSeverity = nameof(Severity.Low),
        string? source = null,
        string? technique = null,
        int page = 1,
        string language = "en")
    {
        if (ParseSeverity(minimumSeverity) is not { } severity)
        {
            return Results.BadRequest(new ApiError("invalid"));
        }

        var found = await incidents.SearchAsync(
            new IncidentQuery(
                open ? [IncidentStatus.New, IncidentStatus.Investigating] : [],
                severity,
                string.IsNullOrWhiteSpace(source) ? null : source.Trim(),
                Math.Clamp(page, 1, MaxPage),
                PageSize,
                mine ? context.GetAccount().Name : null,
                string.IsNullOrWhiteSpace(technique) ? null : rules.FindByTechnique(technique.Trim())),
            cancellationToken);

        return Results.Ok(new IncidentList(
            [.. found.Incidents.Select(summary => ToRow(summary, rules, language))], found.Total, PageSize));
    }

    private static async Task<IResult> ListAssigneesAsync(
        IncidentHandling handling, CancellationToken cancellationToken) =>
        Results.Ok(await handling.ListAssigneesAsync(cancellationToken));

    private static async Task<IResult> ListAlertsAsync(
        IIncidentReader incidents,
        RuleCatalog rules,
        CancellationToken cancellationToken,
        string minimumSeverity = nameof(Severity.Low),
        string? search = null,
        string language = "en")
    {
        if (ParseSeverity(minimumSeverity) is not { } severity)
        {
            return Results.BadRequest(new ApiError("invalid"));
        }

        var alerts = await incidents.ListAlertsAsync(
            new AlertQuery(severity, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), MaxRecentAlerts),
            cancellationToken);

        return Results.Ok(alerts.Select(recent => new RecentAlertRow(
            recent.Alert.Id,
            recent.Alert.IncidentId,
            rules.Describe(recent.Alert.RuleId, language).Title,
            recent.Alert.Severity,
            recent.Alert.SourceIp,
            recent.Alert.Host,
            recent.Alert.LastEventAtUtc,
            recent.Pentest?.Name)));
    }

    private static Severity? ParseSeverity(string value) =>
        Enum.TryParse<Severity>(value, ignoreCase: true, out var severity) && Enum.IsDefined(severity) ? severity : null;

    private static async Task<IResult> GetAsync(
        long id,
        HttpContext context,
        IIncidentReader incidents,
        RuleCatalog rules,
        KnownThreats threats,
        CancellationToken cancellationToken,
        string language = "en")
    {
        if (await incidents.FindAsync(id, cancellationToken) is not { } details)
        {
            return Results.NotFound();
        }

        var showEvidence = RolePermissions.Allows(context.GetAccount().Role, Permission.ViewEvidence);
        var events = details.Evidence.ToDictionary(e => e.Id);
        await threats.EnsureLoadedAsync(cancellationToken);
        var mostSerious = details.Alerts.MaxBy(alert => alert.Severity)!;

        return Results.Ok(new IncidentView(
            ToRow(details.Incident, rules.Describe(mostSerious.RuleId, language).Title, details.Pentest),
            threats.FindLists(details.Incident.SourceIp),
            [.. details.Alerts.Select(alert =>
            {
                var text = rules.Describe(alert.RuleId, language);
                return new AlertView(
                    alert.Id,
                    alert.RuleId,
                    alert.Host,
                    text.Title,
                    text.Description,
                    text.Advice,
                    rules.MitreTechniques(alert.RuleId),
                    alert.Stage,
                    alert.Severity,
                    alert.Confidence,
                    alert.EventCount,
                    alert.FirstEventAtUtc,
                    alert.LastEventAtUtc,
                    showEvidence
                        ? [.. alert.EvidenceIds.Where(events.ContainsKey).Select(eventId => events[eventId]).Select(e =>
                            new EvidenceView(e.OccurredAtUtc, e.Type, e.Source, e.User, e.Excerpt))]
                        : null);
            })],
            [.. details.Activities.Select(a => new ActivityView(a.Id, a.AtUtc, a.Author, a.Status, a.Assignee, a.Note))],
            [.. details.Related.Select(summary => ToRow(summary, rules, language))]));
    }

    private static async Task<IResult> SeparateAsync(
        long id, Guid alertId, HttpContext context, IncidentHandling handling, CancellationToken cancellationToken) =>
        await handling.SeparateAsync(context.GetActor(), id, alertId, cancellationToken) is { } separated
            ? Results.Ok(new SeparatedIncident(separated))
            : Results.NotFound();

    private static async Task<IResult> AddActivityAsync(
        long id,
        IncidentDecision request,
        HttpContext context,
        IncidentHandling handling,
        CancellationToken cancellationToken) =>
        await handling.AddAsync(context.GetActor(), id, request, cancellationToken) switch
        {
            HandlingResult.Saved => Results.NoContent(),
            HandlingResult.NotFound => Results.NotFound(),
            _ => Results.BadRequest(new ApiError("invalid")),
        };

    private static IncidentRow ToRow(Incident incident, string title, Pentest? pentest) => new(
        incident.Id,
        title,
        incident.Status,
        incident.Assignee,
        incident.Severity,
        incident.Stage,
        incident.Outcome,
        incident.SourceIp,
        incident.HostText,
        incident.FirstSeenAtUtc,
        incident.LastSeenAtUtc,
        pentest?.Name);

    /// <param name="Assignee">The user who takes care of it, or null for nobody.</param>
    /// <param name="Pentest">The name of the authorized test it belongs to, or null for a real attack.</param>
    internal sealed record IncidentRow(
        long Id,
        string Title,
        IncidentStatus Status,
        string? Assignee,
        Severity Severity,
        AttackStage Stage,
        AttackOutcome Outcome,
        string? SourceIp,
        string Host,
        DateTimeOffset FirstSeenAt,
        DateTimeOffset LastSeenAt,
        string? Pentest);

    private sealed record IncidentList(IReadOnlyList<IncidentRow> Incidents, int Total, int PageSize);

    private sealed record RecentAlertRow(
        Guid Id,
        long IncidentId,
        string Title,
        Severity Severity,
        string? SourceIp,
        string Host,
        DateTimeOffset LastEventAt,
        string? Pentest);

    /// <param name="ThreatLists">The threat lists on which its source is now.</param>
    private sealed record IncidentView(
        IncidentRow Incident,
        IReadOnlyList<string> ThreatLists,
        IReadOnlyList<AlertView> Alerts,
        IReadOnlyList<ActivityView> Activities,
        IReadOnlyList<IncidentRow> Related);

    /// <param name="Evidence">Null when the role of the reader does not allow to see it.</param>
    private sealed record AlertView(
        Guid Id,
        string RuleId,
        string Host,
        string Title,
        string Description,
        IReadOnlyList<string> Advice,
        IReadOnlyList<string> MitreTechniques,
        AttackStage Stage,
        Severity Severity,
        Confidence Confidence,
        int EventCount,
        DateTimeOffset FirstEventAt,
        DateTimeOffset LastEventAt,
        IReadOnlyList<EvidenceView>? Evidence);

    private sealed record EvidenceView(
        DateTimeOffset OccurredAt, string Type, string Source, string? User, string? Excerpt);

    /// <param name="Assignee">Who takes care of the incident since then, empty for nobody, or null for no change.</param>
    private sealed record ActivityView(
        long Id, DateTimeOffset At, string Author, IncidentStatus? Status, string? Assignee, string? Note);

    private sealed record SeparatedIncident(long Id);
}
