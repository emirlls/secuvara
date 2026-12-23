namespace Secuvara.Sensor.Sources;

/// <summary>Finds files by a path such as <c>/var/www/*/logs/access*.log</c>.</summary>
internal static class PathPattern
{
    private static readonly EnumerationOptions s_options = new()
    {
        IgnoreInaccessible = false,
        MatchType = MatchType.Simple,
        AttributesToSkip = FileAttributes.None,
    };

    /// <summary>Also finds names that continue, because rotated files usually get a number or a date at the end.</summary>
    public static IEnumerable<string> Find(string pattern)
    {
        var root = Path.GetPathRoot(pattern)!;
        var parts = pattern[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<string> directories = [root];

        foreach (var part in parts[..^1])
        {
            directories = part.Contains('*', StringComparison.Ordinal)
                ? directories.Where(Directory.Exists).SelectMany(d => Directory.EnumerateDirectories(d, part, s_options))
                : directories.Select(directory => Path.Combine(directory, part));
        }

        return directories.Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, parts[^1] + "*", s_options));
    }
}
