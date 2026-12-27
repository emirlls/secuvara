namespace Secuvara.Sensor.Parsing;

/// <summary>Event types that are part of the contract with the server.</summary>
internal static class CollectedEventTypes
{
    public const string AuthenticationFailure = "auth.failure";
    public const string AuthenticationSuccess = "auth.success";
    public const string LogCleared = "log.cleared";
    public const string ConnectionBlocked = "net.blocked";
    public const string AdministratorAdded = "account.administrator-added";
    public const string ServiceAdded = "host.service-added";
    public const string TaskAdded = "host.task-added";
    public const string AutorunAdded = "host.autorun-added";
    public const string SshKeyAdded = "account.ssh-key-added";
    public const string LibraryPreloaded = "host.library-preloaded";
    public const string WmiConsumerAdded = "host.wmi-consumer-added";
    public const string CredentialsRead = "process.credentials-read";
    public const string ConnectionOpened = "net.opened";
    public const string WebServerShell = "process.web-server-shell";
    public const string SuspiciousCommand = "process.suspicious-command";
    public const string SuspiciousPowerShell = "powershell.suspicious";

    /// <summary>A script appeared in the folder of a website. The server decides whether it belongs there.</summary>
    public const string ScriptAdded = "file.script";

    public const string WebRequest = "http.request";

    public const string ThreatFound = "av.threat-found";
    public const string ProtectionDisabled = "av.protection-disabled";
}
