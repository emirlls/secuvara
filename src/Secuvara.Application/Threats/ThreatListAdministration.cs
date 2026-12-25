using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Threats;

/// <summary>Manages threat lists, for the command line and the web panel alike.</summary>
public sealed class ThreatListAdministration(
    IThreatListStore store, ThreatListUpdates updates, KnownThreats threats, TimeProvider timeProvider)
{
    private const int MaxLists = 10;

    public Task<IReadOnlyList<ThreatList>> ListAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);

    /// <summary>
    /// Adds a list or replaces the one with the same name, and downloads it. It stays even when that
    /// fails, because the other side may only be busy.
    /// </summary>
    public async Task<ThreatListChange> SaveAsync(
        Actor actor, string name, string address, CancellationToken cancellationToken)
    {
        name = name.Trim();

        if (!RemoteEndpoint.IsValidName(name))
        {
            return new ThreatListChange(ThreatListError.InvalidName);
        }

        if (RemoteEndpoint.ParseAddress(address) is not { } parsed)
        {
            return new ThreatListChange(ThreatListError.InvalidAddress);
        }

        var existing = await store.ListAsync(cancellationToken);
        var before = Find(existing, name);

        if (before is null && existing.Count >= MaxLists)
        {
            return new ThreatListChange(ThreatListError.TooMany);
        }

        var now = timeProvider.GetUtcNow();
        var list = before?.Address == parsed.AbsoluteUri
            ? before
            : new ThreatList { Name = before?.Name ?? name, Address = parsed.AbsoluteUri, NextAttemptAtUtc = now };

        if (list != before)
        {
            await store.SaveAsync(
                list,
                AuditEntry.Create(
                    now,
                    actor,
                    AuditActions.ThreatListSaved,
                    list.Name,
                    before is null ? null : ToPublicAddress(before),
                    ToPublicAddress(list)),
                cancellationToken);
            await threats.ReloadAsync(cancellationToken);
        }

        return new ThreatListChange(ThreatListError.None, await updates.UpdateAsync(list, cancellationToken));
    }

    /// <summary>Downloads a list now. Returns null when there is no such list.</summary>
    public async Task<ThreatList?> UpdateAsync(string name, CancellationToken cancellationToken) =>
        Find(await store.ListAsync(cancellationToken), name) is { } list
            ? await updates.UpdateAsync(list, cancellationToken)
            : null;

    /// <summary>Returns false when there is no such list.</summary>
    public async Task<bool> RemoveAsync(Actor actor, string name, CancellationToken cancellationToken)
    {
        if (Find(await store.ListAsync(cancellationToken), name) is not { } list)
        {
            return false;
        }

        await store.RemoveAsync(
            list.Name,
            AuditEntry.Create(
                timeProvider.GetUtcNow(), actor, AuditActions.ThreatListRemoved, list.Name, before: ToPublicAddress(list)),
            cancellationToken);
        await threats.ReloadAsync(cancellationToken);
        return true;
    }

    /// <summary>Leaves out the query, which contains the key of the customer in some addresses.</summary>
    public static string ToPublicAddress(ThreatList list) => new Uri(list.Address).GetLeftPart(UriPartial.Path);

    private static ThreatList? Find(IReadOnlyList<ThreatList> lists, string name) =>
        lists.FirstOrDefault(list => string.Equals(list.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <param name="Error">Why nothing was saved.</param>
/// <param name="List">The saved list, with how its download went.</param>
public sealed record ThreatListChange(ThreatListError Error, ThreatList? List = null);

public enum ThreatListError
{
    None,
    InvalidName,
    InvalidAddress,
    TooMany,
}
