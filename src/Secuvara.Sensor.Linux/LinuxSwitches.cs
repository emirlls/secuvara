using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Linux;

/// <summary>Finds out whether the system writes what the sensor wants to read.</summary>
internal static class LinuxSwitches
{
    /// <summary>Where the usual tools keep rules that are loaded at the start of the system.</summary>
    private static readonly string[] s_ruleFiles =
        ["/etc/nftables.conf", "/etc/sysconfig/nftables.conf", "/etc/iptables/rules.v4", "/etc/sysconfig/iptables"];

    private static readonly string[] s_journalFolders = ["/run/log/journal", "/var/log/journal"];

    /// <summary>The files are in a folder that is named after the machine.</summary>
    private static readonly EnumerationOptions s_journalFiles = new() { RecurseSubdirectories = true, MaxRecursionDepth = 1 };

    /// <summary>Where syslog writes about logins and accounts, on Debian and on Red Hat.</summary>
    public static IReadOnlyList<string> AuthLogs { get; } = ["/var/log/auth.log", "/var/log/secure"];

    /// <summary>Without a journal and without its replacement, nobody would notice an attack.</summary>
    public static SourceState Journal() =>
        HasJournal() ? SourceState.Working
        : AuthLogs.Any(File.Exists) ? SourceState.NotConfigured
        : SourceState.NotFound;

    /// <summary>The journal is preferred, because ordinary users cannot invent its messages.</summary>
    public static SourceState AuthLog() => HasJournal() ? SourceState.NotConfigured : SourceState.Working;

    public static SourceState Firewall() =>
        HasJournal() && (IsUfwLogging() || IsFirewalldLogging() || s_ruleFiles.Any(HasLogRule))
            ? SourceState.Working
            : SourceState.TurnedOff;

    /// <param name="webFolders">Without a website there is nothing to watch.</param>
    public static SourceState Audit(IReadOnlyList<string> webFolders)
    {
        if (!webFolders.Any(Directory.Exists))
        {
            return SourceState.NotConfigured;
        }

        // The audit system builds this file from all others when it starts.
        return File.Exists("/var/log/audit/audit.log")
            && ReadLines("/etc/audit/audit.rules").Any(line => line.Contains(AuditLogParser.Key, StringComparison.Ordinal))
                ? SourceState.Working
                : SourceState.TurnedOff;
    }

    // With "Storage=none", the program exists, but there is never anything to read.
    private static bool HasJournal() =>
        File.Exists(JournalSource.Journalctl)
        && s_journalFolders.Any(folder =>
            Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.journal", s_journalFiles).Any());

    private static bool IsUfwLogging() =>
        FindSetting("/etc/ufw/ufw.conf", "ENABLED") == "yes"
        && FindSetting("/etc/ufw/ufw.conf", "LOGLEVEL") is { } level && level != "off";

    private static bool IsFirewalldLogging() =>
        FindSetting("/etc/firewalld/firewalld.conf", "LogDenied") is { } denied && denied != "off";

    // "log prefix" in nftables, "-j LOG" in iptables
    private static bool HasLogRule(string path) => ReadLines(path).Any(line =>
        line.Contains(" log ", StringComparison.Ordinal) || line.Contains("-j LOG", StringComparison.Ordinal));

    private static string? FindSetting(string path, string name) => ReadLines(path)
        .FirstOrDefault(line => line.StartsWith($"{name}=", StringComparison.Ordinal))?[(name.Length + 1)..].Trim('"');

    private static IEnumerable<string> ReadLines(string path) => File.Exists(path)
        ? File.ReadLines(path).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#')
        : [];
}
