using System.Net;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Threats;

/// <summary>Answers from memory whether an address is on a threat list.</summary>
public sealed class KnownThreats(IThreatListStore store)
{
    private volatile IReadOnlyList<(string Name, AddressSet Addresses)>? _lists;

    /// <summary>Must finish before the first question.</summary>
    public async Task EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_lists is null)
        {
            await ReloadAsync(cancellationToken);
        }
    }

    /// <summary>Applies a change of the lists.</summary>
    public async Task ReloadAsync(CancellationToken cancellationToken) => _lists =
    [
        .. (await store.LoadContentsAsync(cancellationToken))
            .OrderBy(content => content.Key, StringComparer.OrdinalIgnoreCase)
            .Select(content => (content.Key, new AddressSet(ThreatListText.Parse(content.Value) ?? []))),
    ];

    /// <summary>Returns the names of the lists that contain the address.</summary>
    public IReadOnlyList<string> FindLists(string? ip) =>
        // Some lists contain internal networks, because those must not appear on the internet.
        IPAddress.TryParse(ip, out var address) && !InternalNetworks.Contain(address)
            ? [.. (_lists ?? []).Where(list => list.Addresses.Contains(address)).Select(list => list.Name)]
            : [];

    public bool IsListed(string? ip) => FindLists(ip).Count > 0;
}
