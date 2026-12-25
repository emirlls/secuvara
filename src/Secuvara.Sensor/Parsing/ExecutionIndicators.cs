namespace Secuvara.Sensor.Parsing;

/// <summary>
/// Patterns that mark a command line or a script as one attackers typically use. Each pattern is a
/// group of words; it matches only when every word of the group is present, so that a built-in
/// program is reported for the way it is used, not for being run at all.
/// </summary>
internal static class ExecutionIndicators
{
    private static readonly string[][] s_commands =
    [
        ["certutil", "urlcache"],
        ["certutil", "-decode"],
        ["bitsadmin", "/transfer"],
        ["mshta", "http"],
        ["mshta", "javascript:"],
        ["regsvr32", "/i:", "http"],
        ["rundll32", "javascript:"],
        ["powershell", "-enc"],
        ["powershell", "-encodedcommand"],
        ["pwsh", "-enc"],
        ["wmic", "process", "call", "create"],
        ["msiexec", "/i", "http"],
    ];

    private static readonly string[][] s_scripts =
    [
        ["downloadstring"],
        ["downloadfile"],
        ["-encodedcommand"],
        ["invoke-mimikatz"],
        ["amsiutils"],
        ["amsiinitfailed"],
        ["reflection.assembly", "::load", "frombase64"],
        ["-nop", "-w hidden"],
    ];

    // Ways attackers run code on Linux, mostly through a shell that a service started.
    private static readonly string[][] s_shellCommands =
    [
        ["/dev/tcp/"],
        ["nc -e"],
        ["ncat -e"],
        ["mkfifo", "nc"],
        ["curl", "|sh"],
        ["curl", "| sh"],
        ["curl", "|bash"],
        ["curl", "| bash"],
        ["wget", "|sh"],
        ["wget", "| sh"],
        ["wget", "|bash"],
        ["wget", "| bash"],
        ["base64", "-d", "|"],
        ["base64", "-di", "|"],
        ["base64", "--decode", "|"],
        ["python", "-c", "socket"],
        ["python", "-c", "pty.spawn"],
        ["perl", "-e", "socket"],
        ["chmod", "+x", "/tmp/"],
    ];

    // Hardly anybody needs these every time a shell starts.
    private static readonly string[][] s_shellStartup =
    [
        ["ld_preload="],
        ["/dev/shm/"],
        ["/tmp/."],
        ["base64", "eval"],
    ];

    /// <summary>Returns the name of the matched pattern for a command line, or null for none.</summary>
    public static string? InCommand(string commandLine) => FirstMatch(commandLine, s_commands);

    /// <summary>Returns the name of the matched pattern for a Unix shell command, or null for none.</summary>
    public static string? InShellCommand(string command) => FirstMatch(command, s_shellCommands, ContainsWord);

    /// <summary>Returns the name of the matched pattern for a line that a shell runs at its start, or null for none.</summary>
    public static string? InShellStartup(string line) =>
        InShellCommand(line) ?? FirstMatch(line, s_shellStartup, ContainsWord);

    /// <summary>Returns the name of the matched pattern for a script, or null for none.</summary>
    public static string? InScript(string script) => FirstMatch(script, s_scripts);

    private static string? FirstMatch(string text, string[][] groups, Func<string, string, bool>? contains = null)
    {
        var lower = text.ToLowerInvariant();
        contains ??= (whole, word) => whole.Contains(word, StringComparison.Ordinal);

        return groups
            .FirstOrDefault(group => group.All(word => contains(lower, word)))?[0];
    }

    // "rsync -e" contains "nc -e", and "| sha256sum" contains "| sh". A version may follow, as in python3.
    private static bool ContainsWord(string text, string word)
    {
        for (var i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
        {
            var end = i + word.Length;

            if ((i == 0 || !char.IsLetter(word[0]) || !char.IsLetterOrDigit(text[i - 1]))
                && (end == text.Length || !char.IsLetter(word[^1]) || !char.IsLetter(text[end])))
            {
                return true;
            }
        }

        return false;
    }
}
