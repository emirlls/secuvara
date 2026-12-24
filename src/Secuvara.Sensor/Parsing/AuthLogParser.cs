using System.Globalization;
using System.Text.RegularExpressions;

namespace Secuvara.Sensor.Parsing;

/// <summary>
/// Reads the log that syslog writes about logins and accounts, for systems without a systemd journal.
/// Unlike the journal, it does not say who really wrote a message.
/// </summary>
internal sealed partial class AuthLogParser(TimeProvider timeProvider) : ILogLineParser
{
    /// <summary>More of them in one line would say nothing new.</summary>
    private const int MaxRepetitions = 100;

    private static readonly string[] s_shortTimes = ["MMM d HH:mm:ss", "MMM  d HH:mm:ss"];

    public bool NeedsHeader => false;

    public bool ReadHeader(string line) => false;

    public bool IsIrrelevant(string line) => ReadLine(line) is not null;

    public CollectedEvent? Parse(string line, string sourceRef) => ParseAll(line, sourceRef) is [var first, ..] ? first : null;

    public IReadOnlyList<CollectedEvent> ParseAll(string line, string sourceRef)
    {
        if (ReadLine(line) is not var (time, program, message))
        {
            return [];
        }

        var count = 1;

        // The first message was written as usual, and this line stands for the ones after it.
        if (Repeated().Match(message) is { Success: true } repeated)
        {
            count = int.TryParse(repeated.Groups["count"].Value, CultureInfo.InvariantCulture, out var number)
                ? Math.Clamp(number, 1, MaxRepetitions)
                : MaxRepetitions;
            message = repeated.Groups["message"].Value;
        }

        if (ToEvent(program, message, time, sourceRef) is not { } collected)
        {
            return [];
        }

        return [collected, .. Enumerable.Range(2, count - 1).Select(i => collected with { SourceRef = $"{sourceRef}-{i}" })];
    }

    private static CollectedEvent? ToEvent(string program, string message, DateTimeOffset time, string sourceRef) =>
        program switch
        {
            "sshd" or "sshd-session" => SshdMessageParser.Parse(message)?.ToEvent(message, time, sourceRef),
            "useradd" or "usermod" or "gpasswd" => AccountMessageParser.Parse(message)?.ToEvent(message, time, sourceRef),
            _ => null,
        };

    private (DateTimeOffset Time, string Program, string Message)? ReadLine(string line)
    {
        var match = Line().Match(line);

        return match.Success && ReadTime(match.Groups["time"].Value) is { } time
            ? (time, match.Groups["program"].Value, match.Groups["message"].Value)
            : null;
    }

    private DateTimeOffset? ReadTime(string text)
    {
        if (char.IsAsciiDigit(text[0]))
        {
            return DateTimeOffset.TryParse(
                text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var precise) ? precise : null;
        }

        // The short form has neither a year nor a time zone. Only the year of the line can be a leap year.
        var now = timeProvider.GetLocalNow();

        foreach (var year in new[] { now.Year, now.Year - 1 })
        {
            if (DateTime.TryParseExact(
                    $"{year} {text}",
                    [.. s_shortTimes.Select(format => $"yyyy {format}")],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var local)
                // Clocks may differ a little, but a line from December read in January is from last year.
                && local <= now.DateTime.AddDays(1))
            {
                return new DateTimeOffset(local, timeProvider.LocalTimeZone.GetUtcOffset(local)).ToUniversalTime();
            }
        }

        return null;
    }

    // Dec 24 14:23:15 web-1 sshd[123]: message
    // 2026-12-24T14:23:15.123456+03:00 web-1 sshd[123]: message
    [GeneratedRegex(
        @"^(?<time>[A-Z][a-z]{2} [ \d]\d \d\d:\d\d:\d\d|\d{4}-\d\d-\d\dT\S+) \S+ (?<program>[^\s:\[]+)(\[\d+\])?: (?<message>.*)$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(
        @"^message repeated (?<count>\d+) times: \[ ?(?<message>.*)\]$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex Repeated();
}
