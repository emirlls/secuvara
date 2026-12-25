using System.Net;

namespace Secuvara.Domain.Detection;

/// <summary>Many addresses and networks, any of which is found quickly.</summary>
public sealed class AddressSet
{
    private readonly HashSet<IPNetwork> _networks;
    private readonly int[] _prefixLengths;

    public AddressSet(IEnumerable<IPNetwork> networks)
    {
        _networks = [.. networks];
        _prefixLengths = [.. _networks.Select(network => network.PrefixLength).Distinct()];
    }

    public int Count => _networks.Count;

    public bool Contains(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var bits = address.GetAddressBytes().Length * 8;

        return _prefixLengths.Any(length =>
            length <= bits && _networks.Contains(new IPNetwork(SourceNetwork.Base(address, length), length)));
    }
}
