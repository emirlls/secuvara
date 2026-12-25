using System.Net;
using System.Net.Sockets;

namespace Secuvara.Domain.Detection;

/// <summary>
/// Reduces an address to the small network around it, so that a source keeps one identity even when
/// its exact address changes, as home and mobile addresses often do.
/// </summary>
public static class SourceNetwork
{
    private const int QuarterPrefix = 24; // IPv4: the usual smallest block an owner is given.
    private const int SitePrefix = 64; // IPv6: the block a single site is given.

    /// <summary>Returns the network of the address in its usual form, or null when it is not an address.</summary>
    public static string? Of(string? ip)
    {
        if (!IPAddress.TryParse(ip, out var address))
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var prefix = address.AddressFamily == AddressFamily.InterNetwork ? QuarterPrefix : SitePrefix;
        return $"{Base(address, prefix)}/{prefix}";
    }

    /// <summary>Returns the first address of the network that the address belongs to.</summary>
    internal static IPAddress Base(IPAddress address, int prefix)
    {
        var bytes = address.GetAddressBytes();

        for (var i = 0; i < bytes.Length; i++)
        {
            var kept = Math.Clamp(prefix - (i * 8), 0, 8);
            bytes[i] &= (byte)(0xff << (8 - kept));
        }

        return new IPAddress(bytes);
    }
}
