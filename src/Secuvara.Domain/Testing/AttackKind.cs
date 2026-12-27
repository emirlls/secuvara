namespace Secuvara.Domain.Testing;

/// <summary>What testers call their actions, in words that can be compared with rules.</summary>
public enum AttackKind
{
    PortScan = 0,
    PasswordGuessing = 1,
    WebScan = 2,
    SqlInjection = 3,
    PathTraversal = 4,
    SensitiveFile = 5,
    FileUpload = 6,
    CommandExecution = 7,
    NewAdministrator = 8,

    /// <summary>A new service, scheduled task, autorun entry, SSH key, or another way to come back.</summary>
    Autostart = 9,
    GatewaySpoofing = 10,
    LogClearing = 11,

    /// <summary>Something that no rule looks for.</summary>
    Other = 12,

    /// <summary>A sign-in from a source the account has not been seen from before.</summary>
    NewSourceLogin = 13,
}

public static class AttackKinds
{
    private static readonly Dictionary<AttackKind, Traits> s_traits = new()
    {
        [AttackKind.PortScan] = new(["SCAN-001"], ["firewall/"]),
        [AttackKind.PasswordGuessing] = new(["AUTH-001", "AUTH-002", "AUTH-003"], ["journal/sshd", "syslog/auth", "eventlog/Security"]),
        [AttackKind.WebScan] = new(["WEB-001", "WEB-002"], ["web/"]),
        [AttackKind.SqlInjection] = new(["WEB-003"], ["web/"]),
        [AttackKind.PathTraversal] = new(["WEB-004"], ["web/"]),
        [AttackKind.SensitiveFile] = new(["WEB-005"], ["web/"]),
        [AttackKind.FileUpload] = new(["HOST-005", "WEB-006"], ["files/web", "web/"]),
        [AttackKind.CommandExecution] = new(
            ["HOST-004", "HOST-007", "HOST-008", "HOST-011", "NET-001"],
            ["processes/webserver", "processes/commands", "eventlog/powershell", "eventlog/sysmon"]),
        [AttackKind.NewAdministrator] = new(["HOST-001"], ["journal/accounts", "syslog/auth", "eventlog/Security"]),
        [AttackKind.Autostart] = new(
            ["HOST-002", "HOST-003", "HOST-006", "HOST-009", "HOST-010", "HOST-012"],
            ["files/autostart", "files/startup", "files/ssh-keys", "files/shells", "autorun/registry", "autorun/wmi", "eventlog/System"]),
        [AttackKind.GatewaySpoofing] = new(["ARP-001", "ARP-002", "ARP-003"], ["net/"]),
        [AttackKind.LogClearing] = new(["SELF-002"], ["eventlog/Security"]),
        [AttackKind.NewSourceLogin] = new(["AUTH-004", "AUTH-005"], ["journal/sshd", "syslog/auth", "eventlog/Security"]),
        [AttackKind.Other] = new([], []),
    };

    /// <summary>The rules that are meant to find it.</summary>
    public static IReadOnlyList<string> RulesFor(AttackKind kind) => s_traits[kind].Rules;

    /// <summary>Whether a source of the sensor can contain its traces.</summary>
    public static bool IsSourceOf(AttackKind kind, string source) =>
        s_traits[kind].Sources.Any(prefix => source.StartsWith(prefix, StringComparison.Ordinal));

    private sealed record Traits(string[] Rules, string[] Sources);
}
