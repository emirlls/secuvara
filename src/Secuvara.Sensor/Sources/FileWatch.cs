using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>Files whose appearance is remarkable.</summary>
/// <param name="EventType">What it means when one appears.</param>
/// <param name="Folders">Where to look, including everything below. Missing folders are skipped.</param>
/// <param name="IsMatch">Decides by the path.</param>
/// <param name="Describe">Finds the interesting part of the content, or null to show only the path.</param>
internal sealed record FileWatch(
    string EventType, IReadOnlyList<string> Folders, Func<string, bool> IsMatch, Func<string, string?>? Describe)
{
    // Everything the server looks for has to be here. A test makes sure of that.
    private static readonly string[] s_scriptExtensions =
    [
        ".php", ".php3", ".php4", ".php5", ".php7", ".php8", ".phtml", ".phar", ".asp", ".aspx", ".ashx", ".asmx",
        ".cshtml", ".jsp", ".jspx", ".cgi", ".pl",
    ];

    /// <summary>Whether a changed file is as remarkable as a new one.</summary>
    public bool IncludesChanges { get; init; }

    /// <summary>Files in the folders of websites that a web server would run.</summary>
    public static FileWatch Scripts(IReadOnlyList<string> folders) => new(
        CollectedEventTypes.ScriptAdded,
        folders,
        path => s_scriptExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase),
        Describe: null);
}

/// <summary>What the operating system knows about a file.</summary>
/// <param name="AddedAtUtc">When it came to this place, as far as the owner cannot choose it.</param>
/// <param name="Owner">Null when it belongs to the system.</param>
internal sealed record FileFacts(DateTimeOffset AddedAtUtc, string? Owner);

internal interface IFileFacts
{
    /// <exception cref="IOException">The file is gone.</exception>
    FileFacts Read(string path);
}
