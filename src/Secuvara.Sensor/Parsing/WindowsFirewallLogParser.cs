using System.Globalization;

namespace Secuvara.Sensor.Parsing;

/// <summary>Reads the log of the Windows firewall.</summary>
internal sealed class WindowsFirewallLogParser(BlockedConnections connections) : ILogLineParser
{
    private const string FieldsPrefix = "#Fields:";

    private string[] _fields = [];

    public bool NeedsHeader => true;

    public bool ReadHeader(string line)
    {
        if (line.StartsWith(FieldsPrefix, StringComparison.Ordinal))
        {
            _fields = line[FieldsPrefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        }

        return line.StartsWith('#');
    }

    public bool IsIrrelevant(string line) => _fields.Length > 0 && line.Split(' ').Length == _fields.Length;

    public CollectedEvent? Parse(string line, string sourceRef)
    {
        var values = line.Split(' ');

        // Windows writes the local time.
        if (values.Length != _fields.Length
            || Find("action") != "DROP"
            || Find("path") == "SEND"
            || !DateTimeOffset.TryParseExact(
                $"{Find("date")} {Find("time")}",
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal,
                out var time))
        {
            return null;
        }

        // Every flag is a letter, such as S for SYN.
        var flags = Find("tcpflags") ?? string.Empty;
        return connections.ToEvent(
            new RefusedPacket(
                Find("protocol") ?? string.Empty,
                Find("src-ip"),
                Find("dst-ip"),
                Find("src-port"),
                Find("dst-port"),
                IsAnswer: flags.Contains('A', StringComparison.Ordinal) || flags.Contains('R', StringComparison.Ordinal)),
            time.ToUniversalTime(),
            sourceRef);

        string? Find(string field) => Array.IndexOf(_fields, field) is >= 0 and var index ? values[index] : null;
    }
}
