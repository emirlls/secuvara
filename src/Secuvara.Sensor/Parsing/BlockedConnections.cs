using System.Globalization;
using System.Net;

namespace Secuvara.Sensor.Parsing;

/// <summary>A packet that a firewall refused.</summary>
/// <param name="Protocol">Such as TCP.</param>
/// <param name="Source">The address it came from.</param>
/// <param name="Destination">The address it was sent to.</param>
/// <param name="SourcePort">The port it was sent from.</param>
/// <param name="Port">The port it was sent to.</param>
/// <param name="IsAnswer">Whether it belongs to a connection that already existed.</param>
internal sealed record RefusedPacket(
    string Protocol, string? Source, string? Destination, string? SourcePort, string? Port, bool IsAnswer);

/// <summary>Reduces refused packets to who tried which port. Not safe for concurrent use.</summary>
internal sealed class BlockedConnections(TimeProvider timeProvider)
{
    private const int MaxRemembered = 20_000;
    private const int MaxSystemPort = 1023;

    private static readonly TimeSpan s_repeatAfter = TimeSpan.FromMinutes(5);

    private readonly Dictionary<(string Source, string Port), long> _reported = [];

    /// <summary>Returns null for packets that say nothing about an attack, or nothing new.</summary>
    public CollectedEvent? ToEvent(RefusedPacket packet, DateTimeOffset time, string sourceRef)
    {
        if (packet.Protocol is not ("TCP" or "UDP")
            || packet.IsAnswer
            || !IPAddress.TryParse(packet.Source, out var source)
            || !IPAddress.TryParse(packet.Destination, out var destination)
            || IPAddress.IsLoopback(source)
            || IsForEverybody(destination)
            || !TryParsePort(packet.SourcePort, out var sourcePort)
            || !TryParsePort(packet.Port, out var destinationPort)
            // A late answer, for example of a name server. UDP does not say so itself.
            || (packet.Protocol == "UDP" && sourcePort <= MaxSystemPort && destinationPort > MaxSystemPort))
        {
            return null;
        }

        var port = $"{packet.Protocol.ToLowerInvariant()}/{destinationPort}";

        return IsNew($"{source}", port)
            ? new CollectedEvent(
                CollectedEventTypes.ConnectionBlocked,
                time,
                sourceRef,
                $"{source}",
                User: null,
                $"Refused {port} from {source} to {destination}")
            {
                Target = port,
            }
            : null;
    }

    private bool IsNew(string source, string port)
    {
        if (_reported.TryGetValue((source, port), out var last) && timeProvider.GetElapsedTime(last) < s_repeatAfter)
        {
            return false;
        }

        // Attackers can invent addresses. Forgetting only means that something is reported twice.
        if (_reported.Count >= MaxRemembered)
        {
            _reported.Clear();
        }

        _reported[(source, port)] = timeProvider.GetTimestamp();
        return true;
    }

    private static bool IsForEverybody(IPAddress address) =>
        address.IsIPv6Multicast
        || address.Equals(IPAddress.Broadcast)
        || (address.GetAddressBytes() is [>= 224 and <= 239, _, _, _]);

    private static bool TryParsePort(string? text, out int port) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535;
}
