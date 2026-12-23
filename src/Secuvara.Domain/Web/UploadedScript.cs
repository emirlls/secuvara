namespace Secuvara.Domain.Web;

/// <summary>
/// Scripts in folders where visitors store files. Pictures and documents belong there, programs do
/// not. Other folders are left out, because every update of a website adds scripts to them.
/// </summary>
public static class UploadedScript
{
    private static readonly string[] s_folders =
        ["upload", "uploads", "userfiles", "avatars", "attachments", "aspnet_client"];

    public static IReadOnlyList<string> Extensions { get; } =
    [
        ".php", ".php3", ".php4", ".php5", ".php7", ".php8", ".phtml", ".phar", ".asp", ".aspx", ".ashx", ".asmx",
        ".cshtml", ".jsp", ".jspx", ".cgi", ".pl",
    ];

    /// <summary>
    /// Returns the part of the path that the disk and the web server agree on, in lower case, or
    /// null when the path is not a script in such a folder.
    /// </summary>
    public static string? FindName(string path)
    {
        var parts = path.ToLowerInvariant().Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var folder = Array.FindIndex(parts, part => s_folders.Contains(part));

        // Web servers also accept more text after the name of a script.
        var script = folder < 0 ? -1 : Array.FindIndex(parts, folder + 1, IsScript);

        return script < 0 ? null : string.Join('/', parts[folder..(script + 1)]);
    }

    private static bool IsScript(string name) => Extensions.Contains(Path.GetExtension(name));
}
