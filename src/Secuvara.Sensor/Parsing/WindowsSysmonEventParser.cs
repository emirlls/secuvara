using System.Globalization;
using System.Net;
using Secuvara.Sensor.Network;

namespace Secuvara.Sensor.Parsing;

/// <summary>
/// Reads the log of Sysmon, a free tool of Microsoft that says which program started which other,
/// where programs connect to, and who opens the memory of others. Not safe for concurrent use.
/// </summary>
internal sealed class WindowsSysmonEventParser(TimeProvider timeProvider)
{
    public const int ProcessCreated = 1;
    public const int ConnectionOpened = 3;
    public const int ProcessOpened = 10;

    private const string Log = "Sysmon";

    // PROCESS_VM_READ. Without it, the memory cannot be read, and many programs ask for less.
    private const int ReadMemory = 0x10;

    // Windows itself, and its antivirus. Only administrators can write to these folders.
    private static readonly string[] s_trustedReaders =
    [
        @"\windows\system32\csrss.exe",
        @"\windows\system32\lsass.exe",
        @"\windows\system32\lsm.exe",
        @"\windows\system32\mrt.exe",
        @"\windows\system32\services.exe",
        @"\windows\system32\svchost.exe",
        @"\windows\system32\wbem\wmiprvse.exe",
        @"\windows\system32\werfault.exe",
        @"\windows\system32\wininit.exe",
    ];

    private static readonly string[] s_trustedFolders =
        [@"\program files\windows defender\", @"\programdata\microsoft\windows defender\"];

    private readonly Repetitions<(string Program, IPAddress Address)> _connections = new(timeProvider);

    public CollectedEvent? Parse(string xml)
    {
        var record = WindowsEventRecord.Parse(xml);

        return record.Id switch
        {
            ProcessCreated => FindStart(record),
            ConnectionOpened => FindConnection(record),
            ProcessOpened => FindPasswordTheft(record),
            _ => null,
        };
    }

    private static CollectedEvent? FindStart(WindowsEventRecord record)
    {
        if (record.Find("Image") is not { } program)
        {
            return null;
        }

        var parent = record.Find("ParentImage") ?? string.Empty;
        var line = record.Find("CommandLine");
        var command = line is null ? program : CommandText.Mask(line);
        var user = record.Find("User");

        if (WindowsPrograms.IsShellOfWebServer(parent, program))
        {
            return Create(
                CollectedEventTypes.WebServerShell, record, user, $"Parent={parent} User={user} Command={command}", program);
        }

        var pattern = WindowsPrograms.IsShellOfDocument(parent, program)
            ? WindowsPrograms.NameOf(parent)
            : line is null ? null : ExecutionIndicators.InCommand(line);

        return pattern is null
            ? null
            : Create(
                CollectedEventTypes.SuspiciousCommand,
                record,
                user,
                $"Pattern={pattern} Parent={parent} User={user} Command={command}",
                WindowsPrograms.NameOf(program));
    }

    /// <summary>Whether the address is known for attacks is up to the server.</summary>
    private CollectedEvent? FindConnection(WindowsEventRecord record)
    {
        if (record.Find("Image") is not { } program
            || !bool.TryParse(record.Find("Initiated"), out var isInitiated)
            || !isInitiated
            || !IPAddress.TryParse(record.Find("DestinationIp"), out var address)
            || InternalNetworks.Contain(address = Normalize(address))
            || !_connections.IsNew((program, address)))
        {
            return null;
        }

        var user = record.Find("User");
        var port = $"{record.Find("Protocol")}/{record.Find("DestinationPort")}";

        return Create(
            CollectedEventTypes.ConnectionOpened, record, user, $"Program={program} User={user} To={address} Port={port}", program)
            with
        { SourceIp = $"{address}" };
    }

    private static CollectedEvent? FindPasswordTheft(WindowsEventRecord record)
    {
        if (record.Find("SourceImage") is not { } program
            || record.Find("TargetImage") is not { } target
            || !target.EndsWith(@"\lsass.exe", StringComparison.OrdinalIgnoreCase)
            || !CanReadMemory(record.Find("GrantedAccess"))
            || IsTrustedReader(program, target))
        {
            return null;
        }

        // Older versions of Sysmon do not name the account.
        var user = record.Find("SourceUser");

        return Create(
            CollectedEventTypes.CredentialsRead,
            record,
            user,
            $"Program={program} User={user} Access={record.Find("GrantedAccess")}",
            program);
    }

    private static CollectedEvent Create(
        string type, WindowsEventRecord record, string? user, string excerpt, string target) =>
        new(type, record.TimeUtc, record.Reference(Log), SourceIp: null, FindPerson(user), excerpt)
        {
            Target = target,
        };

    // Written as SHOP\anna or NT AUTHORITY\SYSTEM.
    private static string? FindPerson(string? user) =>
        user is null || WindowsEventRecord.IsBackgroundAccount(WindowsPrograms.NameOf(user)) ? null : user;

    private static bool CanReadMemory(string? access) =>
        access?.StartsWith("0x", StringComparison.OrdinalIgnoreCase) == true
        && int.TryParse(access.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rights)
        && (rights & ReadMemory) != 0;

    private static bool IsTrustedReader(string program, string target)
    {
        // Anybody can create the same folders on another drive than the one of Windows.
        if (program.Length <= 2 || program[1] != ':' || !target.StartsWith(program[..2], StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var path = program[2..];

        return !path.Contains("..", StringComparison.Ordinal)
            && (s_trustedReaders.Contains(path, StringComparer.OrdinalIgnoreCase)
                || s_trustedFolders.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)));
    }

    private static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
