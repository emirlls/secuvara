using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Linux;

/// <summary>Finds out whether the system writes what the sensor wants to read.</summary>
internal static class LinuxSwitches
{
    /// <summary>Where the usual tools keep rules that are loaded at the start of the system.</summary>
    private static readonly string[] s_ruleFiles =
        ["/etc/nftables.conf", "/etc/sysconfig/nftables.conf", "/etc/iptables/rules.v4", "/etc/sysconfig/iptables"];

    public static SourceState Firewall() => IsUfwLogging() || IsFirewalldLogging() || s_ruleFiles.Any(HasLogRule)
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
