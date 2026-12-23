using System.Net;

namespace Secuvara.Domain.Web;

/// <summary>Finds out who really sent a request that may have passed through proxies.</summary>
public static class ClientAddress
{
    /// <summary>
    /// Follows the X-Forwarded-For header from its end, because only the last part was written by
    /// the nearest proxy. Whatever stands before an untrusted address may be made up.
    /// </summary>
    public static string? Resolve(string? peer, string? forwardedFor, IReadOnlyCollection<IPNetwork> trustedProxies)
    {
        if (!TryParse(peer, out var client))
        {
            return null;
        }

        var hops = (forwardedFor ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);

        for (var i = hops.Length - 1; i >= 0 && trustedProxies.Any(proxy => proxy.Contains(client)); i--)
        {
            if (!TryParse(hops[i], out var previous))
            {
                break;
            }

            client = previous;
        }

        return client.ToString();
    }

    // Some proxies add the port. One address must not count as several because of how it is written.
    private static bool TryParse(string? text, out IPAddress address)
    {
        address = IPAddress.None;

        if (!IPEndPoint.TryParse(text ?? string.Empty, out var parsed))
        {
            return false;
        }

        address = parsed.Address.IsIPv4MappedToIPv6 ? parsed.Address.MapToIPv4() : parsed.Address;
        return true;
    }
}
