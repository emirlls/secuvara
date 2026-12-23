using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>Follows the access logs of a web server.</summary>
internal sealed partial class WebLogSource(
    string name,
    IReadOnlyList<string> patterns,
    Func<IWebLogParser> createParser,
    TimeProvider timeProvider,
    ILogger<WebLogSource> logger) : ILogSource
{
    /// <summary>How many lines in a row nobody understands before the format must be a different one.</summary>
    private const int MinUnreadableLines = 10;

    private const int CheckedFiles = 5;

    public string Name => name;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var log = new RotatingLog(patterns, position, timeProvider);
        var parsers = new ConditionalWeakTable<LogFile, IWebLogParser>();
        var hasFiles = log.Refresh();

        if (!hasFiles)
        {
            throw position is null
                ? new LogSourceException(SourceState.NotConfigured, "There is no web server log.")
                : Disappeared();
        }

        CheckFormat(log);
        yield return new LogBatch([], log.Position);

        var unreadable = 0;

        while (hasFiles)
        {
            foreach (var (file, lines) in log.ReadNew())
            {
                var parser = parsers.GetValue(file, _ => CreateParser(file, end: lines[0].Offset));
                List<CollectedEvent> events = [];

                foreach (var line in lines)
                {
                    if (Parse(parser, line, file) is { } request)
                    {
                        events.Add(request);
                        unreadable = 0;
                    }
                    else
                    {
                        unreadable += IsContent(line) ? 1 : 0;
                    }
                }

                yield return new LogBatch(events, log.Position);
                cancellationToken.ThrowIfCancellationRequested();
            }

            // Otherwise a changed format would look like a quiet website.
            if (unreadable >= MinUnreadableLines)
            {
                CheckFormat(log);
                unreadable = 0;
            }

            await Task.Delay(PollInterval, timeProvider, cancellationToken);
            hasFiles = log.Refresh();
        }

        throw Disappeared();
    }

    private static LogSourceException Disappeared() =>
        new(SourceState.NotFound, "The web server log disappeared.");

    private void CheckFormat(RotatingLog log)
    {
        var files = log.ActiveFiles.Where(file => file.Content is PlainContent).Take(CheckedFiles).ToList();
        var unreadable = files.Where(file => !IsReadable(file)).ToList();

        if (unreadable.Count > 0 && unreadable.Count == files.Count)
        {
            throw new LogSourceException(SourceState.Failed, $"The format of the log in '{files[0].Directory}' is not supported.");
        }

        foreach (var file in unreadable)
        {
            LogUnknownFormat(file.Directory);
        }
    }

    private bool IsReadable(LogFile file)
    {
        var lines = file.ReadTail();

        if (lines.Count(IsContent) < MinUnreadableLines)
        {
            return true;
        }

        var parser = CreateParser(file, end: lines[0].Offset);
        return lines.Any(line => Parse(parser, line, file) is not null);
    }

    private IWebLogParser CreateParser(LogFile file, long end)
    {
        var parser = createParser();

        if (parser.NeedsHeader)
        {
            foreach (var line in file.ReadUntil(end))
            {
                parser.ReadHeader(line.Text);
            }
        }

        return parser;
    }

    // The offset alone is not enough, because the next file has the same ones. The name of the
    // file would not do either, because it changes.
    private static CollectedEvent? Parse(IWebLogParser parser, LogLine line, LogFile file)
    {
        if (parser.ReadHeader(line.Text))
        {
            return null;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{file.Directory}\n{line.Text}")).AsSpan(0, 8);
        return parser.Parse(line.Text, $"{line.Offset}-{Convert.ToHexStringLower(hash)}");
    }

    private static bool IsContent(LogLine line) => line.Text.Length > 0 && line.Text[0] != '#';

    [LoggerMessage(Level = LogLevel.Warning, Message = "The format of a log in {Directory} is not supported. Attacks on this site are not noticed.")]
    private partial void LogUnknownFormat(string directory);
}
