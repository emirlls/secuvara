using Secuvara.Application.Sensors;
using Secuvara.Domain.Network;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Demo;

/// <summary>A machine that the demo pretends to watch.</summary>
/// <param name="Id">Identifies its sensor.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Sources">What its sensor reads.</param>
internal sealed record DemoMachine(long Id, string Name, IReadOnlyList<SourceHealth> Sources)
{
    public const string Web = "web-1";
    public const string Database = "db-1";
    public const string Office = "office-1";

    /// <summary>Stops answering soon after the start, to show what that looks like.</summary>
    public const string Backup = "backup-1";

    public const string Sysmon = "eventlog/sysmon";
    public const string WmiAutorun = "autorun/wmi";

    private const string LinuxLogins = "journal/sshd";
    private const string WindowsLogins = "eventlog/Security";

    public string LoginSource => IsWindows ? WindowsLogins : LinuxLogins;

    public string ServiceSource => IsWindows ? "eventlog/System" : "files/autostart";

    public string WebSource => IsWindows ? "web/iis" : "web/nginx";

    /// <summary>Whether somebody allowed it to block addresses. The machine of the server shows how it starts.</summary>
    public bool CanBlock => Name is Web or Database or Office;

    private bool IsWindows => Sources.Any(source => source.Name == WindowsLogins);

    /// <summary>The machine of the server, which has the name of this computer.</summary>
    public static DemoMachine Server { get; } = new(
        JoinedSensor.LocalId,
        SensorDirectory.LocalName,
        [Working(LinuxLogins), Working("journal/accounts"), Working("files/autostart"),
            Working("files/ssh-keys"), Working("files/shells"), Working("net/arp")]);

    /// <summary>The others, by the names under which they join.</summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<SourceHealth> Sources)> Others { get; } =
    [
        (Web, [
            Working(LinuxLogins), Working("journal/accounts"), Working("files/autostart"), Working("files/ssh-keys"),
            Working("files/shells"), Working("files/web"), Working("firewall/linux"), Working("processes/webserver"), Working("web/nginx"), Working("net/arp"),
        ]),
        (Database, [
            Working(LinuxLogins), Working("journal/accounts"), Working("files/autostart"), Working("files/ssh-keys"),
            Working("files/shells"), Working("net/arp"),
            new SourceHealth("firewall/linux", SourceState.TurnedOff),
        ]),
        (Office, [
            Working(WindowsLogins), Working("eventlog/System"), Working(Sysmon), Working(WmiAutorun),
            Working("files/autostart"), Working("protection/defender"), Working("net/arp"),
        ]),
        (Backup, [Working(LinuxLogins), Working("journal/accounts")]),
    ];

    /// <summary>What the machine sees in its network.</summary>
    /// <param name="gatewayMac">The hardware that answers for the gateway.</param>
    public static IReadOnlyCollection<Neighbor> SeeNetwork(string gatewayMac) =>
    [
        new("eth0", "192.0.2.1", gatewayMac, IsGateway: true),
        new("eth0", "192.0.2.10", "00:00:5e:00:53:10", IsGateway: false),
        new("eth0", "192.0.2.11", "00:00:5e:00:53:11", IsGateway: false),
        new("eth0", "192.0.2.24", "00:00:5e:00:53:24", IsGateway: false),
    ];

    private static SourceHealth Working(string name) => new(name, SourceState.Working);
}
