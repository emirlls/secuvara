using System.Net;
using System.Net.Sockets;

namespace Secuvara.Application.Settings;

/// <summary>An address, or a network such as 10.0.0.0/24, as it is written in the settings.</summary>
public static class TrustedNetwork
{
    private const int MaxNetworks = 100;

    private const int SmallPrefixLength = 16;
    private const int SmallPrefixLengthV6 = 48;

    /// <summary>Reads a value that was accepted before.</summary>
    public static IPNetwork Parse(string text) => TryParse(text, out var network)
        ? network
        : throw new FormatException($"'{text}' is not a network.");

    /// <summary>Returns the networks of a list separated by commas, or null when one of them is not valid.</summary>
    internal static IReadOnlyList<string>? ParseList(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        return parts.Length <= MaxNetworks && parts.All(part => TryParse(part, out _)) ? parts : null;
    }

    /// <summary>
    /// Returns a network in its usual form, or null when it is not valid or so large that strangers
    /// would be in it.
    /// </summary>
    internal static string? NormalizeSmall(string text) =>
        TryParse(text, out var network) && network.PrefixLength >= SmallestPrefix(network) ? network.ToString() : null;

    internal static bool Overlap(IPNetwork one, IPNetwork other) =>
        one.Contains(other.BaseAddress) || other.Contains(one.BaseAddress);

    /// <summary>Refuses the network that contains every address.</summary>
    internal static bool TryParse(string text, out IPNetwork network)
    {
        if (IPAddress.TryParse(text, out var address))
        {
            network = new IPNetwork(address, address.GetAddressBytes().Length * 8);
            return true;
        }

        // Trusting everybody would let every attacker choose their own address.
        return IPNetwork.TryParse(text, out network) && network.PrefixLength > 0;
    }

    private static int SmallestPrefix(IPNetwork network) =>
        network.BaseAddress.AddressFamily == AddressFamily.InterNetwork ? SmallPrefixLength : SmallPrefixLengthV6;
}
