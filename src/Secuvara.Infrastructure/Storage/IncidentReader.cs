using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Incidents;

namespace Secuvara.Infrastructure.Storage;

internal sealed class IncidentReader(IDbContextFactory<SecuvaraDbContext> contextFactory) : IIncidentReader
{
    public async Task<IReadOnlyList<IncidentSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var incidents = await context.Incidents.AsNoTracking()
            .OrderByDescending(i => i.LastSeenAtUtc)
            .Take(limit)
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

        return new IncidentDetails(incident, alerts, evidence);
    }
}
