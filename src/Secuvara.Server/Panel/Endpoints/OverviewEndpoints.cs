using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Panel.Endpoints;

internal static class OverviewEndpoints
{
    private const int Hours = 24;
    private const int LatestIncidents = 5;

    public static void MapOverview(this IEndpointRouteBuilder api)
    {
        api.MapGet("/overview", GetAsync).Require(Permission.ViewIncidents);
        api.MapGet("/coverage", (SensorMonitor monitor) => ToCoverage(monitor.GetStatus()))
            .Require(Permission.ViewIncidents);
    }

    private static async Task<IResult> GetAsync(
        IIncidentReader incidents,
        RuleCatalog rules,
        SensorMonitor monitor,
        IMailQueue mail,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        string language = "en")
    {
        var now = timeProvider.GetUtcNow();
        var firstHour = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero)
            .AddHours(1 - Hours);
        var failedLogins = await incidents.CountFailedLoginsByHourAsync(firstHour, cancellationToken);
        var open = await incidents.CountOpenAsync(cancellationToken);
        var latest = await incidents.SearchAsync(
            new IncidentQuery(
                [IncidentStatus.New, IncidentStatus.Investigating], Severity.Low, null, Page: 1, LatestIncidents),
            cancellationToken);

        return Results.Ok(new OverviewResponse(
            [.. Enum.GetValues<Severity>().OrderDescending().Select(s => new SeverityCount(s, open.GetValueOrDefault(s)))],
            [.. Enumerable.Range(0, Hours).Select(i => firstHour.AddHours(i))
                .Select(hour => new HourCount(hour, failedLogins.GetValueOrDefault(hour)))],
            [.. latest.Incidents.Select(summary => IncidentEndpoints.ToRow(summary, rules, language))],
            ToCoverage(monitor.GetStatus()),
            (await mail.CountAsync(cancellationToken)).Delayed));
    }

    // What a lost sensor said about its sources no longer means anything.
    private static CoverageResponse ToCoverage(SensorStatus status) => new(
        status.State,
        status.Version?.ToString(),
        status.LastSeenAtUtc,
        status.State == SensorState.Connected
            ? [.. status.Sources.Select(source => new SourceView(source.Name, source.State))]
            : []);

    /// <param name="DelayedMails">How many mails could not be sent so far.</param>
    private sealed record OverviewResponse(
        IReadOnlyList<SeverityCount> Open,
        IReadOnlyList<HourCount> FailedLogins,
        IReadOnlyList<IncidentEndpoints.IncidentRow> Latest,
        CoverageResponse Coverage,
        int DelayedMails);

    private sealed record SeverityCount(Severity Severity, int Count);

    private sealed record HourCount(DateTimeOffset Hour, int Count);

    private sealed record CoverageResponse(
        SensorState Sensor, string? Version, DateTimeOffset? LastSeenAt, IReadOnlyList<SourceView> Sources);

    private sealed record SourceView(string Name, SourceState State);
}
