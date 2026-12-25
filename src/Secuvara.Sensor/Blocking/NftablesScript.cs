using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Secuvara.Sensor.Blocking;

/// <summary>
/// Writes commands for <c>nft</c>. They replace a table of our own in one step and touch no other.
/// </summary>
internal static class NftablesScript
{
    // Creating it first means that deleting it cannot fail.
    private const string Reset = "table inet secuvara\ndelete table inet secuvara\n";

    public static string Create(IReadOnlyList<BlockedAddress> blocked) =>
        blocked.Count == 0 ? Reset : new StringBuilder(Reset)
            .Append("table inet secuvara {\n")
            .Append(Set("blocked4", "ipv4_addr", blocked.Where(b => b.Address.AddressFamily == AddressFamily.InterNetwork)))
            .Append(Set("blocked6", "ipv6_addr", blocked.Where(b => b.Address.AddressFamily == AddressFamily.InterNetworkV6)))
            .Append(Chain("input"))
            // What goes to a container is forwarded.
            .Append(Chain("forward"))
            .Append("}\n")
            .ToString();

    // The kernel ends each block by itself, even if the sensor is gone by then.
    private static string Set(string name, string type, IEnumerable<BlockedAddress> blocked)
    {
        var elements = string.Join(", ", blocked.Select(b => string.Create(
            CultureInfo.InvariantCulture, $"{b.Address} timeout {Math.Max(1, (long)b.Remaining.TotalSeconds)}s")));

        return $"  set {name} {{\n    type {type}\n    flags timeout\n"
            + (elements.Length == 0 ? string.Empty : $"    elements = {{ {elements} }}\n")
            + "  }\n";
    }

    // Before the usual rules, which might accept the address.
    private static string Chain(string hook) =>
        $"  chain {hook} {{\n    type filter hook {hook} priority -10; policy accept;\n"
        + "    ip saddr @blocked4 drop\n    ip6 saddr @blocked6 drop\n  }\n";
}
