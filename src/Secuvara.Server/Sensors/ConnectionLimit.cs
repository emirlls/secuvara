using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Connections;

namespace Secuvara.Server.Sensors;

/// <summary>
/// Closes connections beyond a limit before anything is read from them. A sensor needs one. Many
/// can have the same address, for example behind the router of a branch.
/// </summary>
internal sealed class ConnectionLimit(int total, int perAddress)
{
    private readonly ConcurrentDictionary<IPAddress, int> _open = [];
    private int _count;

    public ConnectionDelegate Apply(ConnectionDelegate next) => async connection =>
    {
        var address = (connection.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;

        try
        {
            if (Interlocked.Increment(ref _count) <= total
                && _open.AddOrUpdate(address, 1, (_, count) => count + 1) <= perAddress)
            {
                await next(connection);
            }
            else
            {
                connection.Abort();
            }
        }
        finally
        {
            Release(address);
        }
    };

    private void Release(IPAddress address)
    {
        Interlocked.Decrement(ref _count);

        // Removes the entry only if nobody else counts on it.
        if (_open.AddOrUpdate(address, 0, (_, count) => Math.Max(0, count - 1)) == 0)
        {
            _open.TryRemove(new KeyValuePair<IPAddress, int>(address, 0));
        }
    }
}
