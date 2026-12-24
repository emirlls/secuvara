using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Secuvara.Sensor.Sources;

/// <param name="Offset">Where the line starts, in bytes.</param>
internal readonly record struct LogLine(long Offset, string Text);

/// <summary>
/// One file of a log, no matter how it is called at the moment. It is recognized by how it begins,
/// because that stays the same when it is renamed and even when it is copied.
/// </summary>
internal sealed class LogFile : IDisposable
{
    private const int MaxPrefixLength = 1024;
    private const int BufferSize = 256 * 1024;
    private const int MaxLines = 1000;

    private int _prefixLength;
    private string _prefixHash;

    /// <summary>Starts reading at the given offset, which must be the start of a line.</summary>
    public LogFile(string directory, LogContent content, long offset)
        : this(prefixLength: 0, prefixHash: string.Empty, offset)
    {
        Attach(directory, content);
        RememberPrefix();
    }

    private LogFile(int prefixLength, string prefixHash, long offset)
    {
        _prefixLength = prefixLength;
        _prefixHash = prefixHash;
        Offset = offset;
    }

    /// <summary>
    /// Kept open while the file is in use, so that it can still be read to its end after somebody
    /// deleted it. Null while there is nothing to read.
    /// </summary>
    public LogContent? Content { get; private set; }

    public string Directory { get; private set; } = string.Empty;

    /// <summary>Everything before was read.</summary>
    public long Offset { get; private set; }

    public DateTime LastWriteTimeUtc { get; set; }

    /// <summary>Identifies the file and how far it was read.</summary>
    public string Position => string.Create(CultureInfo.InvariantCulture, $"{_prefixHash}.{_prefixLength}.{Offset}");

    /// <summary>Continues with a <see cref="Position"/> whose file is yet to be found.</summary>
    public static LogFile Restore(string position) =>
        position.Split('.') is [var hash, var length, var offset]
        && int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var prefixLength)
        && prefixLength <= MaxPrefixLength
        && long.TryParse(offset, NumberStyles.None, CultureInfo.InvariantCulture, out var start)
            ? new LogFile(prefixLength, hash, start)
            : throw new FormatException("The position is not valid.");

    public FileMatch Compare(string directory, LogContent content)
    {
        var length = content.Length;

        if (length >= _prefixLength)
        {
            return HashPrefix(directory, content, _prefixLength) != _prefixHash ? FileMatch.Different
                : length >= Offset ? FileMatch.Same
                : FileMatch.Incomplete;
        }

        // Too short for the usual comparison, so look whether the original began like this.
        return length > 0
            && Content is not null
            && HashPrefix(directory, content, (int)length) == HashPrefix(Directory, Content, (int)length)
                ? FileMatch.Incomplete
                : FileMatch.Different;
    }

    /// <summary>Continues with this content, because the file has another name or place now.</summary>
    public void Attach(string directory, LogContent content)
    {
        Content?.Dispose();
        Directory = directory;
        Content = content;
    }

    /// <summary>Closes the file. It can be attached again later.</summary>
    public void Detach()
    {
        Content?.Dispose();
        Content = null;
    }

    /// <summary>Whether the open file was emptied, so that what is left to read must be somewhere else.</summary>
    public bool WasReplaced() => Content is not null && Compare(Directory, Content) != FileMatch.Same;

    /// <summary>Returns the next complete lines, or nothing at the end.</summary>
    public IReadOnlyList<LogLine> ReadLines()
    {
        var buffer = new byte[BufferSize];

        while (true)
        {
            var read = Content!.Read(buffer, Offset);

            // IIS reserves space at the end, which is filled with zeros until it is used.
            var data = buffer.AsSpan(0, read).TrimEnd((byte)0);
            var lines = Split(data, Offset, out var consumed);

            if (consumed == 0 && read < BufferSize)
            {
                return [];
            }

            // A line that does not fit is not a request. Skip it instead of waiting for its end.
            Offset += consumed > 0 ? consumed : read;
            RememberPrefix();

            if (consumed > 0)
            {
                return lines;
            }
        }
    }

    /// <summary>Reads from the beginning, without changing how far the file was read.</summary>
    public IEnumerable<LogLine> ReadUntil(long end)
    {
        using var reader = new LogFile(prefixLength: MaxPrefixLength, prefixHash: string.Empty, offset: 0);
        reader.Content = Content;

        try
        {
            while (reader.Offset < end && reader.ReadLines() is { Count: > 0 } lines)
            {
                foreach (var line in lines.TakeWhile(line => line.Offset < end))
                {
                    yield return line;
                }
            }
        }
        finally
        {
            // Belongs to this file, not to the reader.
            reader.Content = null;
        }
    }

    /// <summary>Returns the last lines of the file, whether they were read or not.</summary>
    public IReadOnlyList<LogLine> ReadTail()
    {
        var end = Content!.FindEnd();
        var start = Math.Max(0, end - (64 * 1024));
        var buffer = new byte[end - start];
        var read = Content.Read(buffer, start);
        var lines = Split(buffer.AsSpan(0, read), start, out _);

        // The first one is most likely cut off.
        return start == 0 ? lines : [.. lines.Skip(1)];
    }

    public void Dispose() => Detach();

    private static List<LogLine> Split(ReadOnlySpan<byte> data, long offset, out int consumed)
    {
        List<LogLine> lines = [];
        consumed = 0;

        while (lines.Count < MaxLines && data[consumed..].IndexOf((byte)'\n') is >= 0 and var length)
        {
            var line = data.Slice(consumed, length).TrimEnd((byte)'\r').TrimStart((byte)0);
            lines.Add(new LogLine(offset + consumed, Encoding.UTF8.GetString(line)));
            consumed += length + 1;
        }

        return lines;
    }

    private void RememberPrefix()
    {
        var length = (int)Math.Min(MaxPrefixLength, Offset);

        if (length > _prefixLength)
        {
            _prefixHash = HashPrefix(Directory, Content!, length) ?? string.Empty;
            _prefixLength = length;
        }
    }

    // The directory is part of it, because the files of two sites may begin alike.
    private static string? HashPrefix(string directory, LogContent content, int length)
    {
        var name = Encoding.UTF8.GetBytes(directory);
        var data = new byte[name.Length + 1 + length];
        name.CopyTo(data, 0);

        return content.Read(data.AsSpan(name.Length + 1), 0) == length
            ? Convert.ToHexStringLower(SHA256.HashData(data).AsSpan(0, 8))
            : null;
    }
}

internal enum FileMatch
{
    Different,

    /// <summary>Begins the same but is shorter, for example because it is still being copied.</summary>
    Incomplete,
    Same,
}
