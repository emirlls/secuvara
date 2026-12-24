using Secuvara.Application.Settings;

namespace Secuvara.Application.Detection;

/// <summary>
/// Keeps the database below the size that the settings allow. Only events without an alert are
/// deleted for this. Incidents and the audit log stay until they are too old, whatever they need.
/// </summary>
public sealed class StorageLimit(IRetentionStore store, ISettingsStore settings, TimeProvider timeProvider)
{
    private const long BytesPerGigabyte = 1024L * 1024 * 1024;

    // Deleting starts before the limit and goes on for a while, so that it is not needed all the time.
    private const double StartsAt = 0.9;
    private const double StopsAt = 0.8;

    // Rules still count these.
    private static readonly TimeSpan s_recent = TimeSpan.FromHours(1);

    public async Task<StorageUse> GetUseAsync(CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;
        return new StorageUse(await store.GetUsedBytesAsync(cancellationToken), values.StorageLimitGigabytes * BytesPerGigabyte);
    }

    /// <summary>Returns how much was used before anything was deleted, or null when there is enough space.</summary>
    public async Task<StorageUse?> ApplyAsync(CancellationToken cancellationToken)
    {
        var use = await GetUseAsync(cancellationToken);

        if (use.UsedBytes < use.LimitBytes * StartsAt)
        {
            return null;
        }

        var before = timeProvider.GetUtcNow() - s_recent;

        while (await store.GetUsedBytesAsync(cancellationToken) > use.LimitBytes * StopsAt
            && await store.DeleteOldestUnusedEventsAsync(before, cancellationToken) > 0)
        {
        }

        return use;
    }
}

/// <param name="UsedBytes">What the database needs, without the space it can use again.</param>
/// <param name="LimitBytes">What the settings allow.</param>
public sealed record StorageUse(long UsedBytes, long LimitBytes);
