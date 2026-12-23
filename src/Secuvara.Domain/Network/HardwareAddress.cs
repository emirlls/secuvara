using System.Text.RegularExpressions;

namespace Secuvara.Domain.Network;

/// <summary>The hardware address (MAC) of a network device.</summary>
public static partial class HardwareAddress
{
    private const string Nobody = "00:00:00:00:00:00";

    /// <summary>Returns the address in the form 00:1a:2b:3c:4d:5e, or null when it does not belong to a single device.</summary>
    public static string? Normalize(string text)
    {
        if (!Pattern().IsMatch(text))
        {
            return null;
        }

        var address = text.Replace('-', ':').ToLowerInvariant();

        // The lowest bit of the first byte marks addresses of groups.
        var isGroup = (Convert.ToByte(address[..2], 16) & 1) == 1;
        return isGroup || address == Nobody ? null : address;
    }

    [GeneratedRegex(@"\A[0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5}\z")]
    private static partial Regex Pattern();
}
