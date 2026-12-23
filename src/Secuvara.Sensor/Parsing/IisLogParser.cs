using System.Globalization;

namespace Secuvara.Sensor.Parsing;

/// <summary>The W3C format of IIS. Administrators choose the fields, and IIS announces them.</summary>
internal sealed class IisLogParser : ILogLineParser
{
    private const string FieldsPrefix = "#Fields:";
    private const string ForwardedFor = "X-Forwarded-For";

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

    public CollectedEvent? Parse(string line, string sourceRef)
    {
        var values = line.Split(' ');

        if (values.Length != _fields.Length
            || !DateTimeOffset.TryParseExact(
                $"{Find("date")} {Find("time")}",
                "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var time)
            || Find("cs-uri-stem") is not { } path
            || !int.TryParse(Find("sc-status"), NumberStyles.None, CultureInfo.InvariantCulture, out var status))
        {
            return null;
        }

        var target = Find("cs-uri-query") is { } query ? $"{path}?{query}" : path;

        return new CollectedEvent(
            CollectedEventTypes.WebRequest, time, sourceRef, Find("c-ip"), User: null, Excerpt: string.Empty)
        {
            Web = new CollectedWebRequest(
                Find("cs-method") ?? "-",
                target,
                status,
                FindText("cs(User-Agent)"),
                FindText(ForwardedFor) ?? FindText($"cs({ForwardedFor})")),
        };

        string? Find(string field) =>
            Array.FindIndex(_fields, name => name.Equals(field, StringComparison.OrdinalIgnoreCase)) is >= 0 and var index
                && values[index] != "-"
                    ? values[index]
                    : null;

        // IIS writes headers with a plus instead of every space.
        string? FindText(string field) => Find(field)?.Replace('+', ' ');
    }
}
