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
        ["base64", "--decode", "|"],
        ["python", "-c", "socket"],
        ["python", "-c", "pty.spawn"],
        ["perl", "-e", "socket"],
        ["chmod", "+x", "/tmp/"],
    ];

    /// <summary>Returns the name of the matched pattern for a command line, or null for none.</summary>
    public static string? InCommand(string commandLine) => FirstMatch(commandLine, s_commands);

    /// <summary>Returns the name of the matched pattern for a Unix shell command, or null for none.</summary>
    public static string? InShellCommand(string command) => FirstMatch(command, s_shellCommands);

    /// <summary>Returns the name of the matched pattern for a script, or null for none.</summary>
    public static string? InScript(string script) => FirstMatch(script, s_scripts);

    private static string? FirstMatch(string text, string[][] groups)
    {
        var lower = text.ToLowerInvariant();

        return groups
            .FirstOrDefault(group => group.All(word => lower.Contains(word, StringComparison.Ordinal)))?[0];
    }
}
