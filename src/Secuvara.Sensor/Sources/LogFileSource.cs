using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>Follows log files, also while they are rotated.</summary>
internal sealed partial class LogFileSource(
    string name,
    IReadOnlyList<string> patterns,
    Func<ILogLineParser> createParser,
    TimeProvider timeProvider,
    ILogger<LogFileSource> logger) : ILogSource
{
    /// <summary>How many lines in a row nobody understands before the format must be a different one.</summary>
    private const int MinUnreadableLines = 10;

    private const int CheckedFiles = 5;

    /// <summary>The server refuses more at once.</summary>
    private const int MaxBatchSize = 1000;

    private string? _positionWithoutFiles;

    public string Name => name;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var log = new RotatingLog(patterns, position ?? _positionWithoutFiles, timeProvider);
        var parsers = new ConditionalWeakTable<LogFile, ILogLineParser>();
        var hasFiles = log.Refresh();

        if (!hasFiles && position is null)
        {
            // Whatever appears from now on is new, also its first lines.
            _positionWithoutFiles = RotatingLog.StartAt(timeProvider.GetUtcNow());
            throw new LogSourceException(SourceState.NotConfigured, "There is no log.");
        }

        if (!hasFiles)
        {
            throw Disappeared();
        }

        CheckFormat(log);
        var confirmed = log.Position;
        yield return new LogBatch([], confirmed);

        var unreadable = 0;

        while (hasFiles)
        {
            foreach (var (file, lines) in log.ReadNew())
            {
                var parser = parsers.GetValue(file, _ => CreateParser(file, end: lines[0].Offset));
                List<CollectedEvent> events = [];

                foreach (var line in lines)
                {
                    if (Parse(parser, line, file) is { Count: > 0 } collected)
                    {
                        events.AddRange(collected);
                        unreadable = 0;
                    }
                    else if (parser.IsIrrelevant(line.Text))
                    {
                        unreadable = 0;
                    }
                    else
                    {
                        unreadable += IsContent(line) ? 1 : 0;
                    }
                }

                // Only the last part moves the position. The server recognizes parts it already has.
                while (events.Count > MaxBatchSize)
                {
                    yield return new LogBatch(events[..MaxBatchSize], confirmed);
                    events.RemoveRange(0, MaxBatchSize);
                }

                confirmed = log.Position;
                yield return new LogBatch(events, confirmed);
                cancellationToken.ThrowIfCancellationRequested();
            }

            // Otherwise a changed format would look like a quiet day.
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
        new(SourceState.NotFound, "The log disappeared.");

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
        return lines.Any(line => Parse(parser, line, file).Count > 0 || parser.IsIrrelevant(line.Text));
    }

    private ILogLineParser CreateParser(LogFile file, long end)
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
    private static IReadOnlyList<CollectedEvent> Parse(ILogLineParser parser, LogLine line, LogFile file)
    {
        if (parser.ReadHeader(line.Text))
        {
            return [];
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{file.Directory}\n{line.Text}")).AsSpan(0, 8);
        return parser.ParseAll(line.Text, $"{line.Offset}-{Convert.ToHexStringLower(hash)}");
    }

    private static bool IsContent(LogLine line) => line.Text.Length > 0 && line.Text[0] != '#';

    [LoggerMessage(Level = LogLevel.Warning, Message = "The format of a log in {Directory} is not supported. Attacks that it would show are not noticed.")]
    private partial void LogUnknownFormat(string directory);
}
