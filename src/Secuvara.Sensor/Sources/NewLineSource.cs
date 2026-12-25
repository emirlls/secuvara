using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>
/// Reports lines that were added to files, such as keys that may log in. Its position is the set of
/// lines it knows, so that lines are also found that were added while the sensor was stopped.
/// </summary>
internal sealed class NewLineSource(
    string name, IReadOnlyList<LineWatch> watches, IFileFacts facts, TimeProvider timeProvider) : ILogSource
{
    /// <summary>The server refuses longer positions.</summary>
    private const int MaxRemembered = 2_000;

    /// <summary>The position when there are more lines than that. After a restart, all of them count as known.</summary>
    private const string TooMany = "*";

    private const int IdentityLength = 8;
    private const int MaxBatchSize = 200;
    private const int MaxTextLength = 500;
    private const int MaxFileLength = 1024 * 1024;

    /// <summary>
    /// A line is forgotten when it is missing twice in a row. An editor may have emptied the file only
    /// for a moment.
    /// </summary>
    private const int LooksUntilForgotten = 2;

    public string Name => name;

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Which file a line from the position belongs to is not known until it is seen again.
        var known = position is null or TooMany
            ? []
            : position.Chunk(IdentityLength).Select(id => new string(id)).Distinct().ToDictionary(id => id, _ => new Known(null, 0));

        // What is already there is normal. Only later additions are worth telling.
        var isFirst = position is null or TooMany;
        var confirmed = position;

        if (!isFirst)
        {
            yield return new LogBatch([], position!);
        }

        while (true)
        {
            var added = Look(known);
            var next = ToPosition(known);

            if (isFirst)
            {
                added = [];
            }

            // The position only moves on with the last part.
            for (var i = 0; added.Count - i > MaxBatchSize; i += MaxBatchSize)
            {
                yield return new LogBatch(added[i..(i + MaxBatchSize)], confirmed!);
            }

            if (isFirst || added.Count > 0 || next != confirmed)
            {
                yield return new LogBatch(added[(Math.Max(0, added.Count - 1) / MaxBatchSize * MaxBatchSize)..], next);
                confirmed = next;
            }

            isFirst = false;
            await Task.Delay(Interval, timeProvider, cancellationToken);
        }
    }

    /// <summary>Brings what is known up to date and returns what is new.</summary>
    private List<CollectedEvent> Look(Dictionary<string, Known> known)
    {
        List<CollectedEvent> added = [];

        foreach (var watch in watches)
        {
            foreach (var path in watch.FindFiles().Distinct())
            {
                if (ReadLines(path) is not { } lines)
                {
                    continue;
                }

                var found = lines.Select(watch.Examine).OfType<RemarkableLine>()
                    .DistinctBy(line => line.Identity)
                    .ToDictionary(line => Identify(path, line));

                foreach (var (id, line) in found)
                {
                    if (!known.ContainsKey(id) && ToEvent(watch, path, id, line) is { } collected)
                    {
                        added.Add(collected);
                    }

                    known[id] = new Known(path, 0);
                }

                foreach (var (id, state) in known.Where(entry => entry.Value.Path == path && !found.ContainsKey(entry.Key)).ToList())
                {
                    if (state.Missed + 1 >= LooksUntilForgotten)
                    {
                        known.Remove(id);
                    }
                    else
                    {
                        known[id] = state with { Missed = state.Missed + 1 };
                    }
                }
            }
        }

        return added;
    }

    /// <summary>
    /// Returns null when the file cannot be read. Its lines are not forgotten then, because the folder
    /// may be on a disk that comes back later.
    /// </summary>
    private List<string>? ReadLines(string path)
    {
        try
        {
            using var reader = new StreamReader(facts.Open(path));
            var buffer = new char[MaxFileLength];
            var length = reader.ReadBlock(buffer);
            return [.. new string(buffer, 0, length).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        }
        catch (FileNotFoundException) when (Directory.Exists(Path.GetDirectoryName(path)))
        {
            return [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private CollectedEvent? ToEvent(LineWatch watch, string path, string id, RemarkableLine line)
    {
        try
        {
            var now = timeProvider.GetUtcNow();
            var file = facts.Read(path);
            var written = File.GetLastWriteTimeUtc(path).Ticks;
            var text = CommandText.Mask(line.Text);

            return new CollectedEvent(
                watch.EventType,
                file.AddedAtUtc <= now ? file.AddedAtUtc.ToUniversalTime() : now,
                $"{written}-{id}",
                SourceIp: null,
                file.Owner,
                $"{path}: {(text.Length > MaxTextLength ? text[..MaxTextLength] : text)}")
            {
                Target = Path.GetFileName(path),
                File = path,
            };
        }
        catch (IOException)
        {
            // It was deleted a moment ago.
            return null;
        }
    }

    private static string Identify(string path, RemarkableLine line) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"{path}\0{line.Identity}")).AsSpan(0, 6));

    private static string ToPosition(Dictionary<string, Known> known) => known.Count > MaxRemembered
        ? TooMany
        : string.Concat(known.Keys.Order(StringComparer.Ordinal));

    /// <param name="Path">Where the line is, or null when it was not seen since the start.</param>
    /// <param name="Missed">How many times in a row it was missing.</param>
    private sealed record Known(string? Path, int Missed);
}
