using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>
/// Compares folders with what they contained before. Its position is the time of the last look, so
/// that files are also found that appeared while the sensor was stopped.
/// </summary>
internal sealed class NewFileSource(
    string name, IReadOnlyList<FileWatch> watches, IFileFacts facts, TimeProvider timeProvider) : ILogSource
{
    private const int MaxBatchSize = 200;
    private const int MaxDescribedLength = 64 * 1024;

    /// <summary>Large websites are looked at less often, so that this never needs more than a twentieth of a core.</summary>
    private const int MaxShareOfTime = 20;

    private static readonly TimeSpan s_positionInterval = TimeSpan.FromMinutes(1);

    // Following links could lead in circles, or out of the website.
    private static readonly EnumerationOptions s_options = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
    };

    public string Name => name;

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var last = position is null
            ? now
            : DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(position, CultureInfo.InvariantCulture));
        var known = Find();
        yield return new LogBatch([], ToPosition(last));

        // Files whose date is in the future would otherwise be new after every start.
        var added = known.Where(file => file.Facts.AddedAtUtc > last && file.Facts.AddedAtUtc <= now).ToList();
        var lastYield = timeProvider.GetTimestamp();

        while (true)
        {
            // Confirming a position costs a write on the server, so without events it is done rarely.
            if (added.Count > 0 || timeProvider.GetElapsedTime(lastYield) > s_positionInterval)
            {
                foreach (var batch in ToBatches(added, last, now))
                {
                    yield return batch;
                }

                lastYield = timeProvider.GetTimestamp();
            }

            last = now;
            await Task.Delay(Interval, timeProvider, cancellationToken);
            now = timeProvider.GetUtcNow();

            var started = Stopwatch.GetTimestamp();
            var current = Find();
            var before = known.ToDictionary(file => (file.Watch, file.Path), file => file.WrittenAtUtc);
            added = [.. current.Where(file => !before.TryGetValue((file.Watch, file.Path), out var written)
                || (file.Watch.IncludesChanges && written != file.WrittenAtUtc))];
            known = current;

            await Task.Delay(Stopwatch.GetElapsedTime(started) * MaxShareOfTime, timeProvider, cancellationToken);
        }
    }

    private static IEnumerable<LogBatch> ToBatches(IReadOnlyList<WatchedFile> added, DateTimeOffset last, DateTimeOffset now)
    {
        var events = added.Select(file => ToEvent(file, last, now)).ToList();

        // The position only moves on with the last part.
        for (var i = 0; events.Count - i > MaxBatchSize; i += MaxBatchSize)
        {
            yield return new LogBatch(events[i..(i + MaxBatchSize)], ToPosition(last));
        }

        yield return new LogBatch(events[(Math.Max(0, events.Count - 1) / MaxBatchSize * MaxBatchSize)..], ToPosition(now));
    }

    private static string ToPosition(DateTimeOffset time) =>
        time.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

    private List<WatchedFile> Find()
    {
        List<WatchedFile> files = [];
        var hasFolders = false;

        foreach (var watch in watches)
        {
            foreach (var folder in watch.Folders.Where(Directory.Exists))
            {
                hasFolders = true;
                CheckAccess(folder);

                foreach (var path in Directory.EnumerateFiles(folder, "*", s_options).Where(watch.IsMatch))
                {
                    try
                    {
                        files.Add(new WatchedFile(
                            watch, path, new DateTimeOffset(File.GetLastWriteTimeUtc(path)), facts.Read(path)));
                    }
                    catch (IOException)
                    {
                        // It was deleted a moment ago.
                    }
                }
            }
        }

        return hasFolders
            ? files
            : throw new LogSourceException(SourceState.NotConfigured, "None of the folders exists.");
    }

    // Single folders may be closed, but being shut out completely must not look like silence.
    private static void CheckAccess(string folder)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new LogSourceException(SourceState.PermissionDenied, $"No permission to read '{folder}'.", exception);
        }
    }

    private static CollectedEvent ToEvent(WatchedFile file, DateTimeOffset last, DateTimeOffset now)
    {
        // Whoever copies a file may keep its old date. That it is new is known better.
        var added = file.Facts.AddedAtUtc;
        var time = added > last && added <= now ? added : now;
        var version = file.Watch.IncludesChanges ? file.WrittenAtUtc.UtcTicks : added.UtcTicks;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(file.Path)).AsSpan(0, 8);
        var details = file.Watch.Describe is { } describe && ReadStart(file.Path) is { } text && describe(text) is { } found
            ? $": {CommandText.Mask(found)}"
            : string.Empty;

        return new CollectedEvent(
            file.Watch.EventType,
            time.ToUniversalTime(),
            $"{version}-{Convert.ToHexStringLower(hash)}",
            SourceIp: null,
            file.Facts.Owner,
            $"{file.Path}{details}")
        {
            Target = Path.GetFileName(file.Path),
            File = file.Path,
        };
    }

    private static string? ReadStart(string path)
    {
        try
        {
            using var reader = new StreamReader(
                new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            var buffer = new char[MaxDescribedLength];
            return new string(buffer, 0, reader.ReadBlock(buffer));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record WatchedFile(FileWatch Watch, string Path, DateTimeOffset WrittenAtUtc, FileFacts Facts);
}
