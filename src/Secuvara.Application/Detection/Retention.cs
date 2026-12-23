using Secuvara.Application.Settings;

namespace Secuvara.Application.Detection;

/// <summary>Deletes data that is older than the settings allow.</summary>
public sealed class Retention(IRetentionStore store, ISettingsStore settings, TimeProvider timeProvider)
{
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;
        var now = timeProvider.GetUtcNow();

        await store.DeleteUnusedEventsAsync(now.AddDays(-values.EventRetentionDays), cancellationToken);
        await store.DeleteIncidentsAsync(now.AddDays(-values.IncidentRetentionDays), cancellationToken);
        await store.DeleteMailsAsync(now.AddDays(-values.MailRetentionDays), cancellationToken);
        await store.DeleteAuditEntriesAsync(now.AddDays(-values.AuditRetentionDays), cancellationToken);
    }
}
