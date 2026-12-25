using System.Net;

namespace Secuvara.Domain.Detection;

/// <summary>Addresses that do not appear on the internet. Inside a company they belong to its own machines.</summary>
public static class InternalNetworks
{
    private static readonly AddressSet s_networks = new(new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.168.0.0/16",
        "224.0.0.0/3", "::/128", "::1/128", "fc00::/7", "fe80::/10", "ff00::/8",
    }.Select(IPNetwork.Parse));

    public static bool Contain(IPAddress address) => s_networks.Contains(address);
}
