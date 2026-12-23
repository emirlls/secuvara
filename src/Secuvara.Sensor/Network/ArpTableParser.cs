using System.Globalization;

namespace Secuvara.Sensor.Network;

/// <summary>Reads <c>/proc/net/arp</c>.</summary>
public static class ArpTableParser
{
    private const string Ethernet = "0x1";
    private const int CompleteFlag = 0x2;

    // Containers and virtual machines come and go, and a new one may get the address of an old one.
    private static readonly string[] s_internalInterfaces =
        ["docker", "br-", "veth", "virbr", "cni", "flannel", "cali", "podman", "lxc", "lxd"];

    public static IReadOnlyList<NetworkNeighbor> Parse(IEnumerable<string> lines) =>
    [
        .. from line in lines
           let fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
           where fields is [_, Ethernet, _, _, _, _]
               && fields[2].StartsWith("0x", StringComparison.Ordinal)
               && int.TryParse(fields[2].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var flags)
               && (flags & CompleteFlag) != 0
               && !s_internalInterfaces.Any(prefix => fields[5].StartsWith(prefix, StringComparison.Ordinal))
           select new NetworkNeighbor(fields[5], fields[0], fields[3]),
    ];
}
