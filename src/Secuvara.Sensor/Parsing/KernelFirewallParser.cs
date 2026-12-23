namespace Secuvara.Sensor.Parsing;

/// <summary>Reads what ufw, firewalld and rules of nftables or iptables write to the kernel log.</summary>
internal sealed class KernelFirewallParser(BlockedConnections connections)
{
    /// <summary>Marks messages about packets that were let through.</summary>
    private static readonly string[] s_allowed = ["ALLOW", "ACCEPT", "AUDIT"];

    public CollectedEvent? Parse(string message, DateTimeOffset time, string sourceRef)
    {
        var start = message.IndexOf("IN=", StringComparison.Ordinal);

        if (start < 0
            || !message.Contains(" SRC=", StringComparison.Ordinal)
            || s_allowed.Any(word => message.AsSpan(0, start).Contains(word, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var words = message[start..].Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (string.IsNullOrEmpty(Find("IN")))
        {
            return null;
        }

        return connections.ToEvent(
            new RefusedPacket(
                Find("PROTO") ?? string.Empty,
                Find("SRC"),
                Find("DST"),
                Find("SPT"),
                Find("DPT"),
                IsAnswer: words.Contains("ACK") || words.Contains("RST")),
            time,
            sourceRef);

        string? Find(string name) =>
            words.FirstOrDefault(word => word.StartsWith($"{name}=", StringComparison.Ordinal))?[(name.Length + 1)..];
    }
}
