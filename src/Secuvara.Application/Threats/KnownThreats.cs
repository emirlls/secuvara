using System.Net;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Threats;

/// <summary>Answers from memory whether an address is on a threat list.</summary>
public sealed class KnownThreats(IThreatListStore store)
{
    // Some lists contain them, because they must not appear on the internet. Inside a company they
    // belong to its own machines.
    private static readonly AddressSet s_internal = new(new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.168.0.0/16",
        "::/128", "::1/128", "fc00::/7", "fe80::/10",
    }.Select(IPNetwork.Parse));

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
        IPAddress.TryParse(ip, out var address) && !s_internal.Contains(address)
            ? [.. (_lists ?? []).Where(list => list.Addresses.Contains(address)).Select(list => list.Name)]
            : [];

    public bool IsListed(string? ip) => FindLists(ip).Count > 0;
}
