using System.Net;
using System.Net.Sockets;

namespace Secuvara.Sensor.Blocking;

/// <summary>Where the server is, which this machine must never refuse.</summary>
/// <param name="Name">A name or an address, or null for a server on this machine.</param>
public sealed record ServerHost(string? Name)
{
    internal async Task<IReadOnlyList<IPAddress>> FindAddressesAsync(CancellationToken cancellationToken)
    {
        if (Name is null)
        {
            return [];
        }

        try
        {
            return await Dns.GetHostAddressesAsync(Name, cancellationToken);
        }
        catch (SocketException)
        {
            // The connection that brought the blocks exists, so the name is only unknown for a moment.
            return [];
        }
    }
}
