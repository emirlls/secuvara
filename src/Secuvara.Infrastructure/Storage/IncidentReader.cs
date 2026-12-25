using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Incidents;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;
using Secuvara.Domain.Testing;

namespace Secuvara.Infrastructure.Storage;

internal sealed class IncidentReader(IDbContextFactory<SecuvaraDbContext> contextFactory) : IIncidentReader
{
    private const int MaxRelated = 10;
    private const string PatternEscape = "\\";

    public async Task<IReadOnlyList<IncidentSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await SummarizeAsync(context, context.Incidents, skip: 0, limit, cancellationToken);
    }

    public async Task<IncidentPage> SearchAsync(IncidentQuery query, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var matching = context.Incidents.Where(i => i.Severity >= query.MinimumSeverity);

        if (query.Statuses.Count > 0)
        {
            matching = matching.Where(i => query.Statuses.Contains(i.Status));
        }

        if (query.Source is not null)
        {
            matching = matching.Where(i => i.SourceIp != null && i.SourceIp.Contains(query.Source));
        }

        if (query.Assignee is not null)
        {
            matching = matching.Where(i => i.Assignee == query.Assignee);
        }

        if (query.RuleIds is not null)
        {
            matching = matching.Where(i => context.Alerts.Any(a => a.IncidentId == i.Id && query.RuleIds.Contains(a.RuleId)));
        }

        return new IncidentPage(
            await SummarizeAsync(
                context, matching, (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken),
            await matching.CountAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<RecentAlert>> ListAlertsAsync(AlertQuery query, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var matching = context.Alerts.AsNoTracking().Where(a => a.Severity >= query.MinimumSeverity);

        if (query.Text is not null)
        {
            var pattern = $"%{EscapePattern(query.Text)}%";
            matching = matching.Where(a =>
                EF.Functions.Like(a.Host, pattern, PatternEscape)
                || (a.SourceIp != null && EF.Functions.Like(a.SourceIp, pattern, PatternEscape)));
        }

        // The IDs start with the time at which they were created. The time of the events would hide
        // what was read late, for example after the server was off.
        var alerts = await matching.OrderByDescending(a => a.Id).Take(query.Limit).ToListAsync(cancellationToken);
        var incidentIds = alerts.Select(a => a.IncidentId).Distinct().ToList();
        var incidents = await context.Incidents.AsNoTracking()
            .Where(i => incidentIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);
        var pentests = await ListPentestsAsync(context, cancellationToken);

        return [.. alerts.Select(a => new RecentAlert(a, FindPentest(pentests, incidents[a.IncidentId])))];
    }

    public async Task<IncidentDetails?> FindAsync(long id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (await context.Incidents.FindAsync([id], cancellationToken) is not { } incident)
        {
            return null;
        }

        var alerts = await context.Alerts.AsNoTracking()
            .Where(a => a.IncidentId == id)
            .OrderBy(a => a.FirstEventAtUtc)
            .ThenBy(a => a.LastEventAtUtc)
            .ThenBy(a => a.RuleId)
            .ToListAsync(cancellationToken);
        var evidenceIds = alerts.SelectMany(a => a.EvidenceIds).Distinct().ToList();
        var evidence = await context.Events.AsNoTracking()
            .Where(e => evidenceIds.Contains(e.Id))
            .OrderBy(e => e.OccurredAtUtc)
            .ToListAsync(cancellationToken);
        var activities = await context.IncidentActivities.AsNoTracking()
            .Where(a => a.IncidentId == id)
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken);

        var related = await SummarizeAsync(
            context,
            context.Incidents.Where(i => i.Id != id && i.Links.Any(link => incident.Links.Contains(link))),
            skip: 0,
            MaxRelated,
            cancellationToken);

        return new IncidentDetails(incident, alerts, evidence, activities, related, FindPentest(await ListPentestsAsync(context, cancellationToken), incident));
    }

    public async Task<IReadOnlyList<IncidentSummary>> GetAsync(
        IReadOnlyCollection<long> ids, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await SummarizeAsync(
            context, context.Incidents.Where(i => ids.Contains(i.Id)), skip: 0, int.MaxValue, cancellationToken);
    }

    public async Task<IReadOnlyList<IncidentSummary>> ListActiveAsync(
        ReportPeriod period, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await SummarizeAsync(context, ActiveIn(context, period), skip: 0, int.MaxValue, cancellationToken);
    }

    public async Task<IReadOnlyList<TargetCount>> CountByTargetAsync(
        ReportPeriod period, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Only SQL can look into the list of evidence. The network and Secuvara itself are watched
        // too, but they are not services.
        var hits = await context.Database.SqlQuery<Hit>(
            $"""
            SELECT DISTINCT i."Id" AS "IncidentId", e."Source", e."Host"
            FROM "Incidents" AS i
            JOIN "Alerts" AS a ON a."IncidentId" = i."Id"
            JOIN json_each(a."EvidenceIds") AS evidence
            JOIN "Events" AS e ON e."Id" = evidence.value
            WHERE i."LastSeenAtUtc" >= {period.From.UtcTicks} AND i."FirstSeenAtUtc" < {period.To.UtcTicks}
                AND e."Source" NOT LIKE 'net/%' AND e."Source" <> 'secuvara'
            """).ToListAsync(cancellationToken);

        return
        [
            .. hits.CountBy(hit => (hit.Source, hit.Host))
                .OrderByDescending(count => count.Value)
                .ThenBy(count => count.Key.Source, StringComparer.Ordinal)
                .ThenBy(count => count.Key.Host, StringComparer.Ordinal)
                .Select(count => new TargetCount(count.Key.Source, count.Key.Host, count.Value)),
        ];
    }

    public async Task<IReadOnlyDictionary<Severity, int>> CountOpenAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await OpenIn(context)
            .GroupBy(i => i.Severity)
            .Select(group => new { Severity = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Severity, group => group.Count, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<AttackStage, int>> CountOpenByStageAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await OpenIn(context)
            .GroupBy(i => i.Stage)
            .Select(group => new { Stage = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Stage, group => group.Count, cancellationToken);
    }

    public async Task<int> CountStartedAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Incidents.CountAsync(i => i.FirstSeenAtUtc >= since, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<DateTimeOffset, int>> CountFailedLoginsByHourAsync(
        DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Times are stored as ticks, which only SQL can divide.
        var hours = await context.Database.SqlQuery<HourCount>(
            $"""
            SELECT "OccurredAtUtc" / {TimeSpan.TicksPerHour} AS "Hour", COUNT(*) AS "Count"
            FROM "Events"
            WHERE "OccurredAtUtc" >= {since.UtcTicks} AND "Type" = {EventTypes.AuthenticationFailure}
            GROUP BY 1
            """).ToListAsync(cancellationToken);

        return hours.ToDictionary(h => new DateTimeOffset(h.Hour * TimeSpan.TicksPerHour, TimeSpan.Zero), h => h.Count);
    }

    private static IQueryable<Incident> OpenIn(SecuvaraDbContext context) =>
        context.Incidents.Where(i => i.Status == IncidentStatus.New || i.Status == IncidentStatus.Investigating);

    private static IQueryable<Incident> ActiveIn(SecuvaraDbContext context, ReportPeriod period) =>
        context.Incidents.Where(i => i.LastSeenAtUtc >= period.From && i.FirstSeenAtUtc < period.To);

    private static async Task<IReadOnlyList<IncidentSummary>> SummarizeAsync(
        SecuvaraDbContext context,
        IQueryable<Incident> matching,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var incidents = await matching.AsNoTracking()
            .OrderByDescending(i => i.LastSeenAtUtc)
            .ThenByDescending(i => i.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        var ids = incidents.Select(i => i.Id).ToList();
        var alerts = await context.Alerts
            .Where(a => ids.Contains(a.IncidentId))
            .OrderByDescending(a => a.Severity)
            .Select(a => new { a.IncidentId, a.RuleId })
            .ToListAsync(cancellationToken);
        var ruleIds = alerts.ToLookup(a => a.IncidentId, a => a.RuleId);

        var pentests = await ListPentestsAsync(context, cancellationToken);

        return
        [
            .. incidents.Select(i => new IncidentSummary(i, [.. ruleIds[i.Id].Distinct()], FindPentest(pentests, i))),
        ];
    }

    private static Task<List<Pentest>> ListPentestsAsync(SecuvaraDbContext context, CancellationToken cancellationToken) =>
        context.Pentests.AsNoTracking().OrderBy(p => p.Id).ToListAsync(cancellationToken);

    private static string EscapePattern(string text) => text
        .Replace(PatternEscape, PatternEscape + PatternEscape, StringComparison.Ordinal)
        .Replace("%", PatternEscape + "%", StringComparison.Ordinal)
        .Replace("_", PatternEscape + "_", StringComparison.Ordinal);

    private static Pentest? FindPentest(List<Pentest> pentests, Incident incident) =>
        pentests.FirstOrDefault(pentest => pentest.Covers(incident));

    private sealed record Hit(long IncidentId, string Source, string Host);

    private sealed record HourCount(long Hour, int Count);
}
