using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Detection;
using Secuvara.Application.Mail;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Infrastructure.Storage;

internal sealed class DetectionStore(IDbContextFactory<SecuvaraDbContext> contextFactory)
    : IDetectionStore, IRetentionStore
{
    // Others can write between two steps, and the size is measured again.
    private const int DeletedAtOnce = 5000;

    public async Task<string?> GetPositionAsync(EventSource source, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return (await context.Positions.FindAsync([source.SensorId, source.Name], cancellationToken))?.Position;
    }

    public async Task<DetectionHistory> LoadHistoryAsync(
        long sensorId, TimeSpan duration, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var end = await context.Events
            .Where(e => e.SensorId == sensorId && e.OccurredAtUtc <= now)
            .MaxAsync(e => (DateTimeOffset?)e.OccurredAtUtc, cancellationToken) ?? now;
        var since = end - duration;

        return new DetectionHistory(
            await context.Events.AsNoTracking()
                .Where(e => e.SensorId == sensorId && e.OccurredAtUtc >= since)
                .OrderBy(e => e.OccurredAtUtc)
                .ToListAsync(cancellationToken),
            await context.Alerts.AsNoTracking()
                .Where(a => a.SensorId == sensorId && a.LastEventAtUtc >= since)
                .ToListAsync(cancellationToken));
    }

    public async Task<long> GetLastIncidentIdAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Incidents.MaxAsync(i => (long?)i.Id, cancellationToken) ?? 0;
    }

    public async Task<IReadOnlyList<SecurityEvent>> LoadKnownLoginSourcesAsync(
        long sensorId, IReadOnlyCollection<string> eventTypes, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var sources = await context.Events.AsNoTracking()
            .Where(e => e.SensorId == sensorId
                && eventTypes.Contains(e.Type)
                && e.SourceIp != null
                && e.User != null
                && e.OccurredAtUtc >= since)
            .Select(e => new { e.Type, e.Host, e.User, e.SourceIp })
            .Distinct()
            .ToListAsync(cancellationToken);

        return
        [
            .. sources.Select(s => new SecurityEvent
            {
                Id = Guid.NewGuid(),
                Type = s.Type,
                OccurredAtUtc = since,
                ObservedAtUtc = since,
                Source = string.Empty,
                SourceRef = string.Empty,
                Host = s.Host,
                User = s.User,
                SourceIp = s.SourceIp,
            }),
        ];
    }

    public async Task<IReadOnlySet<string>> FindKnownReferencesAsync(
        EventSource source, IReadOnlyCollection<string> sourceRefs, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Events
            .Where(e => e.SensorId == source.SensorId && e.Source == source.Name && sourceRefs.Contains(e.SourceRef))
            .Select(e => e.SourceRef)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<Incident?> FindOpenIncidentAsync(
        IReadOnlyCollection<string> links, DateTimeOffset seenAfter, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Incidents.AsNoTracking()
            .Where(i => i.LastSeenAtUtc >= seenAfter && i.Links.Any(link => links.Contains(link)))
            .Where(i => i.Status == IncidentStatus.New || i.Status == IncidentStatus.Investigating)
            .OrderByDescending(i => i.LastSeenAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Incident> GetIncidentAsync(long id, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Incidents.AsNoTracking().SingleAsync(i => i.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Alert>> ListAlertsAsync(long incidentId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Alerts.AsNoTracking()
            .Where(a => a.IncidentId == incidentId)
            .ToListAsync(cancellationToken);
    }

    public async Task SeparateAsync(
        Incident remaining, Incident separated, Alert alert, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        context.Incidents.Add(separated);
        var entry = context.Incidents.Update(remaining);
        entry.Property(i => i.Status).IsModified = false;
        entry.Property(i => i.Assignee).IsModified = false;
        context.Alerts.Update(alert);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task CommitAsync(IngestionResult result, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        context.Events.AddRange(result.Events);
        context.Incidents.AddRange(result.NewIncidents);
        context.Incidents.UpdateRange(result.ChangedIncidents);

        // Somebody may have changed the status or the assignee since the incident was read.
        foreach (var incident in result.ChangedIncidents)
        {
            context.Entry(incident).Property(i => i.Status).IsModified = incident.IsReopened;
            context.Entry(incident).Property(i => i.Assignee).IsModified = false;
        }

        context.Alerts.AddRange(result.NewAlerts);
        context.Alerts.UpdateRange(result.ChangedAlerts);
        await AddNoticesAsync(context, result.Notices, cancellationToken);
        await AddNoticesAsync(context, result.WebhookNotices, cancellationToken);
        await SavePositionAsync(context, result, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);

        var evidence = result.NewAlerts.Concat(result.ChangedAlerts).SelectMany(a => a.EvidenceIds).Distinct().ToList();

        if (evidence.Count > 0)
        {
            await context.Events
                .Where(e => evidence.Contains(e.Id))
                .ExecuteUpdateAsync(
                    set => set.SetProperty(e => EF.Property<bool>(e, SecuvaraDbContext.IsEvidence), true),
                    cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> DeleteUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Events
            .Where(e => e.OccurredAtUtc < before && !EF.Property<bool>(e, SecuvaraDbContext.IsEvidence))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> DeleteOldestUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Events
            .Where(e => e.OccurredAtUtc < before && !EF.Property<bool>(e, SecuvaraDbContext.IsEvidence))
            .OrderBy(e => e.OccurredAtUtc)
            .Take(DeletedAtOnce)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<long> GetUsedBytesAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Database
            .SqlQuery<long>(
                $"""
                SELECT (page_count - freelist_count) * page_size AS "Value"
                FROM pragma_page_count(), pragma_freelist_count(), pragma_page_size()
                """)
            .SingleAsync(cancellationToken);
    }

    public async Task<int> DeleteIncidentsAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var count = await context.Incidents.Where(i => i.LastSeenAtUtc < before).ExecuteDeleteAsync(cancellationToken);
        await context.Events.Where(e => e.OccurredAtUtc < before).ExecuteDeleteAsync(cancellationToken);

        return count;
    }

    public async Task<int> DeleteMailsAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Mails
            .Where(m => m.CreatedAtUtc < before && m.State != MailState.Waiting)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> DeleteAuditEntriesAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.AuditEntries.Where(e => e.AtUtc < before).ExecuteDeleteAsync(cancellationToken);
    }

    private static async Task AddNoticesAsync(
        SecuvaraDbContext context, IReadOnlyCollection<PendingNotice> notices, CancellationToken cancellationToken)
    {
        if (notices.Count == 0)
        {
            return;
        }

        // Somebody may have removed a recipient since. That must not keep the incident from being saved.
        var addresses = await context.Recipients.Select(r => r.Address).ToListAsync(cancellationToken);
        context.PendingNotices.AddRange(notices.Where(notice => addresses.Contains(notice.RecipientAddress)));
    }

    private static async Task AddNoticesAsync(
        SecuvaraDbContext context, IReadOnlyCollection<PendingWebhookNotice> notices, CancellationToken cancellationToken)
    {
        if (notices.Count == 0)
        {
            return;
        }

        // The same is true for webhooks.
        var names = await context.Webhooks.Select(w => w.Name).ToListAsync(cancellationToken);
        context.PendingWebhookNotices.AddRange(notices.Where(notice => names.Contains(notice.WebhookName)));
    }

    private static async Task SavePositionAsync(
        SecuvaraDbContext context, IngestionResult result, CancellationToken cancellationToken)
    {
        if (result.Position is null)
        {
            return;
        }

        if (await context.Positions.FindAsync([result.Source.SensorId, result.Source.Name], cancellationToken) is { } existing)
        {
            existing.Position = result.Position;
        }
        else
        {
            context.Positions.Add(new SourcePosition
            {
                SensorId = result.Source.SensorId,
                Source = result.Source.Name,
                Position = result.Position,
            });
        }
    }
}
