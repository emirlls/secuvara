using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Sensors;
using Secuvara.Application.Threats;
using Secuvara.Application.Trends;
using Secuvara.Application.Updates;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Server.Devices;
using Secuvara.Server.Sensors;

namespace Secuvara.Server.Panel.Endpoints;

internal static class OverviewEndpoints
{
    private const int Hours = 24;
    private const int LatestIncidents = 5;

    public static void MapOverview(this IEndpointRouteBuilder api)
    {
        api.MapGet("/overview", GetAsync).Require(Permission.ViewIncidents);
    }

    private static async Task<IResult> GetAsync(
        IIncidentReader incidents,
        RuleCatalog rules,
        SensorDirectory directory,
        JoinCodes codes,
        DeviceDirectory devices,
        IMailQueue mail,
        IWebhookStore webhooks,
        IThreatListStore threatLists,
        UpdateCheck updates,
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
            await incidents.CountStartedAsync(now.AddHours(-Hours), cancellationToken),
            TrendReport.CountStages(await incidents.CountOpenByStageAsync(cancellationToken)),
            [.. latest.Incidents.Select(summary => IncidentEndpoints.ToRow(summary, rules, language))],
            SensorEndpoints.ToCoverage(directory, codes, devices),
            (await mail.CountAsync(cancellationToken)).Delayed,
            (await webhooks.ListAsync(cancellationToken)).Count(webhook => webhook.Failure is not null),
            (await threatLists.ListAsync(cancellationToken)).Count(list => list.Failure is not null),
            updates.Newer is { } newer ? new NewVersion(newer.ToString(), UpdateCheck.Page) : null));
    }

    /// <param name="Started">How many incidents started in the last hours.</param>
    /// <param name="Stages">How far the open incidents got.</param>
    /// <param name="DelayedMails">How many mails could not be sent so far.</param>
    /// <param name="FailingWebhooks">How many webhooks could not be reached at the last attempt.</param>
    /// <param name="FailingThreatLists">How many threat lists could not be updated at the last attempt.</param>
    /// <param name="NewVersion">Null when none is known.</param>
    private sealed record OverviewResponse(
        IReadOnlyList<SeverityCount> Open,
        IReadOnlyList<HourCount> FailedLogins,
        int Started,
        IReadOnlyDictionary<AttackStage, int> Stages,
        IReadOnlyList<IncidentEndpoints.IncidentRow> Latest,
        SensorEndpoints.CoverageResponse Coverage,
        int DelayedMails,
        int FailingWebhooks,
        int FailingThreatLists,
        NewVersion? NewVersion);

    private sealed record NewVersion(string Version, Uri Page);

    private sealed record SeverityCount(Severity Severity, int Count);

    private sealed record HourCount(DateTimeOffset Hour, int Count);
}
