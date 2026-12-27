using System.Net;

namespace Secuvara.Sensor.Network;

/// <summary>Addresses that do not appear on the internet. The server has the same list, but the sensor does not depend on it.</summary>
internal static class InternalNetworks
{
    private static readonly IPNetwork[] s_networks =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12",
            "192.168.0.0/16", "224.0.0.0/3", "::/128", "::1/128", "fc00::/7", "fe80::/10", "ff00::/8",
        }.Select(IPNetwork.Parse),
    ];

    public static bool Contain(IPAddress address) => s_networks.Any(network => network.Contains(address));
}
