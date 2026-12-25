using System.Net;
using System.Net.Sockets;

namespace Secuvara.Application.Threats;

/// <summary>Reads lists with one address or network per line, as most of them are published.</summary>
public static class ThreatListText
{
    // A mistake in a list must not turn a large part of the internet into attackers.
    private const int LargestPrefix = 8;
    private const int LargestPrefixV6 = 16;

    private static readonly char[] s_comments = ['#', ';'];
    private static readonly char[] s_separators = [' ', '\t', ',', '\r'];

    /// <summary>Returns the networks, or null when most lines are something else.</summary>
    public static IReadOnlyList<IPNetwork>? Parse(string text)
    {
        List<IPNetwork> networks = [];
        var others = 0;

        foreach (var line in text.Split('\n'))
        {
            var end = line.IndexOfAny(s_comments);
            var entry = (end < 0 ? line : line[..end]).Split(s_separators, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

            if (entry is null)
            {
                continue;
            }

            if (TryParse(entry, out var network))
            {
                networks.Add(network);
            }
            else
            {
                others++;
            }
        }

        return networks.Count > others ? networks : null;
    }

    private static bool TryParse(string entry, out IPNetwork network)
    {
        if (IPAddress.TryParse(entry, out var address))
        {
            // "42" is an address too, but nobody writes it like that.
            network = new IPNetwork(address, address.GetAddressBytes().Length * 8);
            return entry.Contains('.') || entry.Contains(':');
        }

        return IPNetwork.TryParse(entry, out network)
            && network.PrefixLength >= (network.BaseAddress.AddressFamily == AddressFamily.InterNetwork
                ? LargestPrefix
                : LargestPrefixV6);
    }
}
