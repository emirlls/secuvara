using System.Globalization;
using System.Net;
using Secuvara.Domain.Events;

namespace Secuvara.Domain.Devices;

/// <summary>
/// Decides which refused packets say something about an attack. The sensor has the same rules for the
/// firewall of its machine; the two programs share nothing but their messages.
/// </summary>
internal static class RefusedConnection
{
    private const int MaxSystemPort = 1023;

    public static DeviceFact? Read(
        string? protocol, string? source, string? destination, string? sourcePort, string? port, bool isAnswer)
    {
        var name = protocol?.ToLowerInvariant() switch
        {
            "tcp" or "6" => "tcp",
            "udp" or "17" => "udp",
            _ => null,
        };

        if (name is null
            || isAnswer
            || !IPAddress.TryParse(source, out var from)
            || !IPAddress.TryParse(destination, out var to)
            || IPAddress.IsLoopback(from)
            || IsForEverybody(to)
            || !TryParsePort(sourcePort, out var openedFrom)
            || !TryParsePort(port, out var openedTo)
            // A late answer, for example of a name server. UDP does not say so itself.
            || (name == "udp" && openedFrom <= MaxSystemPort && openedTo > MaxSystemPort))
        {
            return null;
        }

        return new DeviceFact(EventTypes.ConnectionBlocked, $"{from}", Port: $"{name}/{openedTo}");
    }

    private static bool IsForEverybody(IPAddress address) =>
        address.IsIPv6Multicast || address.GetAddressBytes() is [>= 224 and <= 239, _, _, _] or [_, _, _, 255];

    private static bool TryParsePort(string? text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535;
}
