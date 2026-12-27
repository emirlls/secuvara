namespace Secuvara.Domain.Events;

public static class EventTypes
{
    public const string AuthenticationFailure = "auth.failure";
    public const string AuthenticationSuccess = "auth.success";
    public const string LogCleared = "log.cleared";

    /// <summary>A program that introduces itself as a scanner.</summary>
    public const string WebScanner = "web.scanner";

    /// <summary>A request for an address that does not exist.</summary>
    public const string WebMissing = "web.missing";

    public const string WebInjection = "web.injection";
    public const string WebTraversal = "web.traversal";

    /// <summary>A successful answer for a file that should not be public.</summary>
    public const string WebExposure = "web.exposure";

    /// <summary>An answer of a script in a folder where visitors store files.</summary>
    public const string WebUploadedScript = "web.uploaded-script";

    /// <summary>The firewall refused a connection from outside.</summary>
    public const string ConnectionBlocked = "net.blocked";

    /// <summary>An account got full control over the machine or the domain.</summary>
    public const string AdministratorAdded = "account.administrator-added";

    public const string ServiceAdded = "host.service-added";

    /// <summary>A program will be started at certain times from now on.</summary>
    public const string TaskAdded = "host.task-added";

    /// <summary>A program will run at every start, from a registry autorun key or a startup folder.</summary>
    public const string AutorunAdded = "host.autorun-added";

    /// <summary>A key may log in to an account from now on.</summary>
    public const string SshKeyAdded = "account.ssh-key-added";

    /// <summary>Every program loads a library from now on, which can hide things from it.</summary>
    public const string LibraryPreloaded = "host.library-preloaded";

    /// <summary>Windows will run a command whenever something happens, without any file or registry key.</summary>
    public const string WmiConsumerAdded = "host.wmi-consumer-added";

    /// <summary>A program read the memory in which Windows keeps passwords of people who are signed in.</summary>
    public const string CredentialsRead = "process.credentials-read";

    /// <summary>A program on the machine connected to an address on the internet.</summary>
    public const string ConnectionOpened = "net.opened";

    /// <summary>The web server started a command line.</summary>
    public const string WebServerShell = "process.web-server-shell";

    /// <summary>A command line that matches a way attackers abuse built-in programs.</summary>
    public const string SuspiciousCommand = "process.suspicious-command";

    /// <summary>A PowerShell script with contents that attackers typically use.</summary>
    public const string SuspiciousPowerShell = "powershell.suspicious";

    /// <summary>A program appeared in a folder where visitors store files.</summary>
    public const string ScriptUploaded = "file.uploaded-script";

    /// <summary>The gateway answers with a hardware address that nobody approved.</summary>
    public const string GatewayChanged = "arp.gateway-changed";

    /// <summary>Another address uses the hardware address of the gateway.</summary>
    public const string GatewayShared = "arp.gateway-shared";

    /// <summary>An address moved to other hardware.</summary>
    public const string AddressChanged = "arp.address-changed";

    /// <summary>Raised by the server itself when it can no longer see what it should.</summary>
    public const string VisibilityLost = "visibility.lost";

    /// <summary>Raised by the server itself when the database gets close to its limit.</summary>
    public const string StorageNearlyFull = "storage.nearly-full";

    /// <summary>The antivirus reported malware on the machine.</summary>
    public const string ThreatFound = "av.threat-found";

    /// <summary>The antivirus, or its real-time protection, was turned off.</summary>
    public const string ProtectionDisabled = "av.protection-disabled";
}
