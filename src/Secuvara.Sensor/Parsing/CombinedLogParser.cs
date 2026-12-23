using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Secuvara.Sensor.Parsing;

/// <summary>
/// The "combined" format, which nginx and Apache use unless told otherwise, and its common
/// variations: without browser, with a virtual host in front, or with X-Forwarded-For at the end.
/// </summary>
internal sealed partial class CombinedLogParser : ILogLineParser
{
    public bool NeedsHeader => false;

    public bool ReadHeader(string line) => false;

    public CollectedEvent? Parse(string line, string sourceRef)
    {
        var match = LinePattern().Match(line);

        // The user name is the only part before the time that a client can choose. It may contain
        // brackets but no quotes, so the last bracket before the request belongs to the time.
        if (!match.Success
            || match.Groups["head"].Value is var head && head.LastIndexOf('[') is var bracket && bracket < 0
            || !head.EndsWith("] ", StringComparison.Ordinal)
            || !DateTimeOffset.TryParseExact(
                head[(bracket + 1)..^2],
                "dd/MMM/yyyy:HH:mm:ss zzz",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal,
                out var time))
        {
            return null;
        }

        var (method, target) = SplitRequest(Unescape(match.Groups["request"].Value));

        return new CollectedEvent(
            CollectedEventTypes.WebRequest, time, sourceRef, FindAddress(head), User: null, Excerpt: string.Empty)
        {
            Web = new CollectedWebRequest(
                method,
                target,
                int.Parse(match.Groups["status"].ValueSpan, CultureInfo.InvariantCulture),
                Optional(match.Groups["agent"]),
                Optional(match.Groups["forwarded"])),
        };
    }

    // Some configurations write the name of the site first.
    private static string? FindAddress(string head) =>
        head.Split(' ', 3).Take(2).FirstOrDefault(part => IPAddress.TryParse(part, out _));

    private static (string Method, string Target) SplitRequest(string request)
    {
        var start = request.IndexOf(' ', StringComparison.Ordinal);
        var end = request.LastIndexOf(" HTTP/", StringComparison.Ordinal);

        return start > 0 && end > start ? (request[..start], request[(start + 1)..end]) : ("-", request);
    }

    private static string? Optional(Group group) =>
        group.Success && group.Value is not ("-" or "") ? Unescape(group.Value) : null;

    private static string Unescape(string text)
    {
        if (!text.Contains('\\', StringComparison.Ordinal))
        {
            return text;
        }

        var bytes = new List<byte>(text.Length);
        var position = 0;

        foreach (Match escape in EscapePattern().Matches(text))
        {
            bytes.AddRange(Encoding.UTF8.GetBytes(text[position..escape.Index]));
            position = escape.Index + escape.Length;

            if (escape.Groups["hex"] is { Success: true } hex)
            {
                bytes.Add(byte.Parse(hex.ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                continue;
            }

            bytes.AddRange(Encoding.UTF8.GetBytes(escape.Value[1] switch
            {
                'n' => "\n",
                'r' => "\r",
                't' => "\t",
                var other => other.ToString(),
            }));
        }

        bytes.AddRange(Encoding.UTF8.GetBytes(text[position..]));
        return Encoding.UTF8.GetString([.. bytes]);
    }

    [GeneratedRegex(
        """
        \A(?<head>[^"]*)"(?<request>(?>[^"\\]|\\.)*)"[ ](?<status>[0-9]{3})[ ](?:[0-9]+|-)
        (?:[ ]"(?>[^"\\]|\\.)*"[ ]"(?<agent>(?>[^"\\]|\\.)*)"(?:[ ]"(?<forwarded>(?>[^"\\]|\\.)*)")?)?
        """,
        RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex LinePattern();

    [GeneratedRegex(@"\\(?:x(?<hex>[0-9A-Fa-f]{2})|.)", RegexOptions.Singleline)]
    private static partial Regex EscapePattern();
}
