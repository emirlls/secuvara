namespace Secuvara.Domain.Detection;

/// <summary>What attackers want to achieve with a step, in the order of the ATT&amp;CK matrix.</summary>
public enum AttackTactic
{
    Reconnaissance,
    ResourceDevelopment,
    InitialAccess,
    Execution,
    Persistence,
    PrivilegeEscalation,
    Stealth,
    DefenseImpairment,
    CredentialAccess,
    Discovery,
    LateralMovement,
    Collection,
    CommandAndControl,
    Exfiltration,
    Impact,
}

/// <param name="Id">Such as T1110.001.</param>
/// <param name="Name">The official name, which is not translated.</param>
/// <param name="Tactics">What it is used for, in the order of the matrix.</param>
public sealed record AttackTechnique(string Id, string Name, IReadOnlyList<AttackTactic> Tactics);

/// <summary>The part of MITRE ATT&amp;CK that the rules refer to.</summary>
public static class AttackTechniques
{
    /// <summary>The version of ATT&amp;CK for Enterprise that the names and tactics were taken from.</summary>
    public const string Version = "20.2";

    public static IReadOnlyList<AttackTechnique> All { get; } =
    [
        new("T1003.001", "LSASS Memory", [AttackTactic.CredentialAccess]),
        new("T1046", "Network Service Discovery", [AttackTactic.Discovery]),
        new("T1053", "Scheduled Task/Job",
            [AttackTactic.Execution, AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1059", "Command and Scripting Interpreter", [AttackTactic.Execution]),
        new("T1059.001", "PowerShell", [AttackTactic.Execution]),
        new("T1071", "Application Layer Protocol", [AttackTactic.CommandAndControl]),
        new("T1078", "Valid Accounts",
            [AttackTactic.InitialAccess, AttackTactic.Persistence, AttackTactic.PrivilegeEscalation, AttackTactic.Stealth]),
        new("T1098", "Account Manipulation", [AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1098.004", "SSH Authorized Keys", [AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1110", "Brute Force", [AttackTactic.CredentialAccess]),
        new("T1110.001", "Password Guessing", [AttackTactic.CredentialAccess]),
        new("T1110.003", "Password Spraying", [AttackTactic.CredentialAccess]),
        new("T1190", "Exploit Public-Facing Application", [AttackTactic.InitialAccess]),
        new("T1204", "User Execution", [AttackTactic.Execution]),
        new("T1218", "System Binary Proxy Execution", [AttackTactic.Stealth]),
        new("T1505.003", "Web Shell", [AttackTactic.Persistence]),
        new("T1543", "Create or Modify System Process", [AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1546.003", "Windows Management Instrumentation Event Subscription",
            [AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1546.004", "Unix Shell Configuration Modification",
            [AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1547", "Boot or Logon Autostart Execution", [AttackTactic.Persistence, AttackTactic.PrivilegeEscalation]),
        new("T1552.001", "Credentials In Files", [AttackTactic.CredentialAccess]),
        new("T1557.002", "ARP Cache Poisoning", [AttackTactic.CredentialAccess, AttackTactic.Collection]),
        new("T1574.006", "Dynamic Linker Hijacking", [AttackTactic.Execution, AttackTactic.Stealth]),
        new("T1595.002", "Vulnerability Scanning", [AttackTactic.Reconnaissance]),
        new("T1595.003", "Wordlist Scanning", [AttackTactic.Reconnaissance]),
        new("T1685", "Disable or Modify Tools", [AttackTactic.DefenseImpairment]),
        new("T1685.005", "Clear Windows Event Logs", [AttackTactic.DefenseImpairment]),
    ];
}
