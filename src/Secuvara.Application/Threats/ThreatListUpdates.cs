using Secuvara.Domain.Detection;

namespace Secuvara.Application.Threats;

/// <summary>Downloads the lists. When that fails, the last copy stays in use.</summary>
public sealed class ThreatListUpdates(
    IThreatListStore store, IThreatListSource source, KnownThreats threats, TimeProvider timeProvider)
{
    public async Task UpdateDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        foreach (var list in await store.ListAsync(cancellationToken))
        {
            if (list.NextAttemptAtUtc <= now)
            {
                await UpdateAsync(list, cancellationToken);
            }
        }
    }

    /// <summary>Downloads a list now and returns it with how that went.</summary>
    public async Task<ThreatList> UpdateAsync(ThreatList list, CancellationToken cancellationToken)
    {
        var (text, failure, detail) = await source.DownloadAsync(new Uri(list.Address), cancellationToken);
        var networks = text is null ? null : ThreatListText.Parse(text);
        var now = timeProvider.GetUtcNow();

        if (networks is null)
        {
            var failed = list.Failed(failure ?? ThreatListFailureCode.NotAList, detail, now);
            await store.SaveAttemptAsync(failed, content: null, cancellationToken);
            return failed;
        }

        // Without the comments and duplicates, which nobody needs again.
        var entries = networks.Select(network => network.ToString()).Distinct().ToList();
        var updated = list.Updated(entries.Count, now);
        await store.SaveAttemptAsync(updated, string.Join('\n', entries), cancellationToken);
        await threats.ReloadAsync(cancellationToken);
        return updated;
    }
}
