using System.Globalization;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Sources;

/// <summary>
/// All files of a log. Files that are renamed, copied, emptied or compressed in between are read exactly once.
/// </summary>
internal sealed class RotatingLog : IDisposable
{
    // Busy servers may have thousands of old files. Only the newest ones can still be growing.
    private const int MaxActiveFiles = 40;
    private const int MaxSavedFiles = 300;

    /// <summary>How many times a file that was deleted is still looked at, because somebody may still write to it.</summary>
    private const int MaxMisses = 60;

    private static readonly TimeSpan s_clockTolerance = TimeSpan.FromMinutes(1);

    private static readonly string[] s_unsupported = [".bz2", ".xz", ".zst", ".zip"];

    private readonly IReadOnlyList<string> _patterns;
    private readonly Dictionary<string, Entry> _entries = [];
    private readonly Dictionary<LogFile, int> _files = [];
    private readonly TimeProvider _timeProvider;
    private readonly DateTime _since;
    private bool _isFirstVisit;

    /// <param name="patterns">Paths in which every part may contain wildcards.</param>
    /// <param name="position">Where to continue, or null to skip everything that exists.</param>
    /// <param name="timeProvider">Provides the time.</param>
    public RotatingLog(IReadOnlyList<string> patterns, string? position, TimeProvider timeProvider)
    {
        _patterns = patterns;
        _timeProvider = timeProvider;
        _isFirstVisit = position is null;
        Position = position ?? string.Empty;

        // The version is there for the day when this has to change.
        if (position?.Split('|') is ["1", var time, var files])
        {
            _since = DateTimeOffset.FromUnixTimeSeconds(long.Parse(time, CultureInfo.InvariantCulture)).UtcDateTime;

            foreach (var file in files.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                _files.Add(LogFile.Restore(file), 0);
            }
        }
        else
        {
            _since = timeProvider.GetUtcNow().UtcDateTime;
        }
    }

    /// <summary>Everything that was read so far, as text that can be saved.</summary>
    public string Position { get; private set; }

    /// <summary>The files that are in use, the one that was written last first.</summary>
    public IReadOnlyList<LogFile> ActiveFiles =>
        [.. _files.Keys.Where(file => file.Content is not null).OrderByDescending(file => file.LastWriteTimeUtc)];

    /// <summary>Returns the position from which everything is read that is written after this time.</summary>
    public static string StartAt(DateTimeOffset time) => ToPosition(time, files: []);

    /// <summary>Looks for new, renamed and deleted files. Returns whether there are any files.</summary>
    public bool Refresh()
    {
        foreach (var file in _files.Keys.Where(file => file.WasReplaced()))
        {
            file.Detach();
        }

        // Oldest first, so that events arrive in the order in which they happened.
        var all = FindPaths();
        var paths = all.Where(path => !LogContent.IsCompressed(path.FullName)).ToList();
        HashSet<LogFile> found = [];
        List<FileInfo> unknown = [];

        for (var i = 0; i < paths.Count; i++)
        {
            if (Visit(paths[i], isActive: paths.Count - i <= MaxActiveFiles, isNewAllowed: false) is { } file)
            {
                found.Add(file);
            }
            else
            {
                unknown.Add(paths[i]);
            }
        }

        // A copy can only be told from a new file once the original was found.
        foreach (var path in unknown)
        {
            if (Visit(path, isActive: true, isNewAllowed: true) is { } file)
            {
                found.Add(file);
            }
        }

        // Last, because a file is only deleted after its compressed copy is complete.
        var archived = all.Except(paths).Select(path => VisitArchive(path, found)).OfType<LogFile>().ToHashSet();

        foreach (var path in _entries.Keys.Except(all.Select(path => path.FullName)).ToList())
        {
            _entries.Remove(path);
        }

        ForgetMissing(found, archived);

        if (_isFirstVisit)
        {
            _isFirstVisit = false;
            SavePosition();
        }

        return paths.Count > 0;
    }

    /// <summary>Reads everything that is new. <see cref="Position"/> includes what was returned last.</summary>
    public IEnumerable<(LogFile File, IReadOnlyList<LogLine> Lines)> ReadNew()
    {
        // Files that were written at the same time stay in the order in which they were found, oldest first.
        foreach (var file in _files.Keys.Where(file => file.Content is not null).OrderBy(file => file.LastWriteTimeUtc).ToList())
        {
            while (file.ReadLines() is { Count: > 0 } lines)
            {
                SavePosition();
                yield return (file, lines);
            }

            // Nobody writes to it anymore.
            if (file.Content is CompressedContent)
            {
                file.Detach();
            }
        }
    }

    public void Dispose()
    {
        foreach (var file in _files.Keys)
        {
            file.Dispose();
        }
    }

    private LogFile? Visit(FileInfo path, bool isActive, bool isNewAllowed)
    {
        var known = _entries.GetValueOrDefault(path.FullName);

        if (known is not null && _files.ContainsKey(known.File)
            && known.Length == path.Length && known.LastWriteTimeUtc == path.LastWriteTimeUtc
            && !isActive)
        {
            known.File.Detach();
            return known.File;
        }

        var content = TryOpen(path.FullName);

        if (content is null)
        {
            return null;
        }

        var file = Identify(path, content) ?? (isNewAllowed ? TryAdd(path, content) : null);

        if (file is null)
        {
            content.Dispose();
            return null;
        }

        // A copy that is longer than the original has taken its place.
        if (file.Content is null
            || content.Length > file.Content.Length)
        {
            file.Attach(path.DirectoryName!, content);
        }
        else if (file.Content != content)
        {
            content.Dispose();
        }

        file.LastWriteTimeUtc = path.LastWriteTimeUtc;
        _entries[path.FullName] = new Entry(file, path.Length, path.LastWriteTimeUtc);
        return file;
    }

    /// <summary>Reads the rest of a file that was compressed before it was read to its end.</summary>
    private LogFile? VisitArchive(FileInfo path, HashSet<LogFile> found)
    {
        var known = _entries.GetValueOrDefault(path.FullName);

        if (known is not null && _files.ContainsKey(known.File)
            && known.Length == path.Length && known.LastWriteTimeUtc == path.LastWriteTimeUtc
            && (known.IsRead || known.File.Content is not null))
        {
            return known.File;
        }

        var isOld = path.LastWriteTimeUtc < _since - s_clockTolerance;

        // Most of them were read long ago. Do not even open them unless something is missing.
        if (isOld && _files.Keys.All(file => file.Content is not null || found.Contains(file)))
        {
            return null;
        }

        var content = TryOpen(path.FullName);

        if (content is not CompressedContent archive)
        {
            return null;
        }

        var file = Identify(path, archive);

        if (file is null)
        {
            file = isOld ? null : TryAdd(path, archive);
        }
        else if (file.Content is null && !archive.EndsAt(file.Offset))
        {
            file.Attach(path.DirectoryName!, archive);
            file.LastWriteTimeUtc = path.LastWriteTimeUtc;
        }

        var isUsed = file?.Content == archive;

        if (!isUsed)
        {
            archive.Dispose();
        }

        if (file is not null)
        {
            _entries[path.FullName] = new Entry(file, path.Length, path.LastWriteTimeUtc)
            {
                IsRead = isUsed || file.Content is null,
            };
        }

        return file;
    }

    private LogFile? Identify(FileInfo path, LogContent content)
    {
        var directory = path.DirectoryName!;
        return _files.Keys.FirstOrDefault(file => file.Compare(directory, content) == FileMatch.Same);
    }

    /// <summary>Returns null for a file that has no content yet or is still being copied.</summary>
    private LogFile? TryAdd(FileInfo path, LogContent content)
    {
        var directory = path.DirectoryName!;

        if (_files.Keys.FirstOrDefault(file => file.Compare(directory, content) == FileMatch.Incomplete) is { } original)
        {
            // The original may be gone already, so do not forget it in the meantime.
            _files[original] = 0;
            return null;
        }

        var end = content.FindEnd();

        if (end == 0)
        {
            return null;
        }

        var isOld = _isFirstVisit || path.LastWriteTimeUtc < _since - s_clockTolerance;
        var added = new LogFile(directory, content, isOld ? end : 0);
        _files.Add(added, 0);
        return added;
    }

    /// <param name="found">Files that exist as they were written.</param>
    /// <param name="archived">Files of which a compressed copy exists.</param>
    private void ForgetMissing(HashSet<LogFile> found, HashSet<LogFile> archived)
    {
        foreach (var file in _files.Keys.ToList())
        {
            if (found.Contains(file))
            {
                _files[file] = 0;
            }
            else if (archived.Contains(file))
            {
                // Do not keep the space of a deleted file occupied, but remember that it was read.
                if (file.Content is PlainContent && ++_files[file] > MaxMisses)
                {
                    file.Detach();
                }
            }
            else if (++_files[file] > MaxMisses || (file.Content is null && _files[file] > 1))
            {
                Forget(file);
            }
        }
    }

    private void Forget(LogFile file)
    {
        _files.Remove(file);
        file.Dispose();
    }

    private static LogContent? TryOpen(string path)
    {
        try
        {
            return LogContent.Open(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // It was renamed or deleted a moment ago.
            return null;
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new LogSourceException(SourceState.PermissionDenied, $"No permission to read '{path}'.", exception);
        }
    }

    private List<FileInfo> FindPaths()
    {
        try
        {
            return _patterns.SelectMany(PathPattern.Find)
                .Where(path => !s_unsupported.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Distinct()
                .Select(path => new FileInfo(path))
                .Where(path => path.Exists)
                .OrderBy(path => path.LastWriteTimeUtc)
                .ToList();
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new LogSourceException(SourceState.PermissionDenied, "No permission to list the logs.", exception);
        }
    }

    private void SavePosition()
    {
        var files = _files.Keys
            .Where(file => file.Offset > 0)
            .OrderBy(file => file.LastWriteTimeUtc)
            .TakeLast(MaxSavedFiles)
            .Select(file => file.Position);

        Position = ToPosition(_timeProvider.GetUtcNow(), files);
    }

    private static string ToPosition(DateTimeOffset time, IEnumerable<string> files) =>
        string.Create(CultureInfo.InvariantCulture, $"1|{time.ToUnixTimeSeconds()}|{string.Join(';', files)}");

    private sealed record Entry(LogFile File, long Length, DateTime LastWriteTimeUtc)
    {
        /// <summary>Whether nothing is left to read in a compressed file once it is closed.</summary>
        public bool IsRead { get; init; }
    }
}
