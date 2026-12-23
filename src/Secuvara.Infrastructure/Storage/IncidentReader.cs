using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Incidents;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Infrastructure.Storage;

internal sealed class IncidentReader(IDbContextFactory<SecuvaraDbContext> contextFactory) : IIncidentReader
{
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

        return new IncidentPage(
            await SummarizeAsync(
                context, matching, (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken),
            await matching.CountAsync(cancellationToken));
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

        return new IncidentDetails(incident, alerts, evidence, activities);
    }

    public async Task<IReadOnlyDictionary<Severity, int>> CountOpenAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Incidents
            .Where(i => i.Status == IncidentStatus.New || i.Status == IncidentStatus.Investigating)
            .GroupBy(i => i.Severity)
            .Select(group => new { Severity = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Severity, group => group.Count, cancellationToken);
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

        return [.. incidents.Select(i => new IncidentSummary(i, [.. ruleIds[i.Id].Distinct()]))];
    }

    private sealed record HourCount(long Hour, int Count);
}
