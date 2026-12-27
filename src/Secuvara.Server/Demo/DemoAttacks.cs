using System.Globalization;
using Secuvara.Application.Detection;
using Secuvara.Domain.Events;

namespace Secuvara.Server.Demo;

/// <summary>What a sensor would report about an attack. All addresses are reserved for examples.</summary>
/// <param name="Machine">The machine that is attacked.</param>
internal sealed class DemoAttacks(DemoMachine machine)
{
    private const string Browser = "Mozilla/5.0";
    private const string Script = "/uploads/thumb.php";

    public DemoBatch ScanPorts(DateTimeOffset at, string ip) => Create("firewall/linux", Enumerable.Range(0, 14).Select(i =>
        Event(EventTypes.ConnectionBlocked, at.AddSeconds(i)) with
        {
            SourceIp = ip,
            Target = Text($"{20 + (i * 3)}/tcp"),
            Excerpt = Text($"Blocked {ip} -> {20 + (i * 3)}/tcp"),
        }));

    /// <param name="at">When the first password is tried.</param>
    /// <param name="ip">Where the attacker is.</param>
    /// <param name="user">The account that is tried.</param>
    /// <param name="succeeds">Whether a password is right in the end.</param>
    public DemoBatch GuessPasswords(DateTimeOffset at, string ip, string user, bool succeeds = false) => Create(
        machine.LoginSource,
        [
            .. Enumerable.Range(0, 14).Select(i => FailLogin(at.AddSeconds(i * 4), ip, user)),
            .. succeeds
                ? [Event(EventTypes.AuthenticationSuccess, at.AddMinutes(1)) with
                {
                    SourceIp = ip,
                    User = user,
                    Excerpt = $"Accepted password for {user} from {ip}",
                }]
                : Array.Empty<SecurityEvent>(),
        ]);

    /// <summary>Somebody who mistyped a password. Not enough for an incident.</summary>
    public DemoBatch Mistype(DateTimeOffset at, string ip, string user) =>
        Create(machine.LoginSource, [FailLogin(at, ip, user)]);

    public DemoBatch ScanWebsite(DateTimeOffset at, string ip) =>
        Create(machine.WebSource, [Request(EventTypes.WebScanner, at, ip, "/", 200, "sqlmap/1.8")]);

    public DemoBatch InjectSql(DateTimeOffset at, string ip) => Create(machine.WebSource, Enumerable.Range(0, 5).Select(i =>
        Request(EventTypes.WebInjection, at.AddSeconds(i * 7), ip, "/item", 200, query: Text($"?id={i}+union+select+1,2"))));

    public DemoBatch TraversePaths(DateTimeOffset at, string ip) => Create(
        machine.WebSource,
        [Request(EventTypes.WebTraversal, at, ip, "/download", 400, query: "?file=../../../../etc/passwd")]);

    public DemoBatch FindSecrets(DateTimeOffset at, string ip) =>
        Create(machine.WebSource, [Request(EventTypes.WebExposure, at, ip, "/.env", 200)]);

    /// <summary>Uses a script that was uploaded to the website, up to an administrator of its own.</summary>
    public IReadOnlyList<DemoBatch> TakeOver(DateTimeOffset at, string ip) =>
    [
        ScanWebsite(at, ip),
        InjectSql(at.AddMinutes(4), ip),
        Create("files/web",
        [
            Event(EventTypes.ScriptUploaded, at.AddMinutes(11)) with
            {
                User = "www-data",
                Target = "/var/www/html" + Script,
                File = "/var/www/html" + Script,
                Excerpt = "New file /var/www/html" + Script,
            },
        ]),
        Create(machine.WebSource, [Request(EventTypes.WebUploadedScript, at.AddMinutes(12), ip, Script, 200) with { File = Script }]),
        Create("processes/webserver",
        [
            Event(EventTypes.WebServerShell, at.AddMinutes(13)) with
            {
                User = "www-data", Target = "/usr/bin/dash", Excerpt = "www-data started sh -c id",
            },
        ]),
        Create("journal/accounts",
        [
            Event(EventTypes.AdministratorAdded, at.AddMinutes(19)) with
            {
                User = "www-data", Target = "support", Excerpt = "add 'support' to group 'sudo'",
            },
        ]),
    ];

    public DemoBatch AddService(DateTimeOffset at, string user, string name) => Create(machine.ServiceSource,
    [
        Event(EventTypes.ServiceAdded, at) with { User = user, Target = name, Excerpt = $"New service {name}" },
    ]);

    public DemoBatch AddKey(DateTimeOffset at, string user) => Create("files/ssh-keys",
    [
        Event(EventTypes.SshKeyAdded, at) with
        {
            User = user,
            Target = "authorized_keys",
            Excerpt = $"/home/{user}/.ssh/authorized_keys: ssh-ed25519 SHA256:ZkAslGjFiUHdGf/WUL8rQvkib4PTvQatUV0OUQSncCA root@kali",
        },
    ]);

    /// <summary>Guesses a password, and takes the ones of everybody else from the memory of Windows.</summary>
    public IReadOnlyList<DemoBatch> StealPasswords(DateTimeOffset at, string ip, string user)
    {
        const string Program = @"C:\Users\Public\update.exe";
        var account = $@"OFFICE\{user}";

        return
        [
            GuessPasswords(at, ip, user, succeeds: true),
            Create(DemoMachine.Sysmon,
            [
                Event(EventTypes.ConnectionOpened, at.AddMinutes(6)) with
                {
                    SourceIp = ip, User = account, Target = Program, Excerpt = $"Program={Program} User={account} To={ip} Port=tcp/443",
                },
                Event(EventTypes.CredentialsRead, at.AddMinutes(9)) with
                {
                    User = account, Target = Program, Excerpt = $"Program={Program} User={account} Access=0x1010",
                },
            ]),
            Create(DemoMachine.WmiAutorun,
            [
                Event(EventTypes.WmiConsumerAdded, at.AddMinutes(14)) with
                {
                    User = account, Target = "Updater", Excerpt = $@"root\subscription\CommandLineEventConsumer\Updater: {Program}",
                },
            ]),
        ];
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static SecurityEvent FailLogin(DateTimeOffset at, string ip, string user) =>
        Event(EventTypes.AuthenticationFailure, at) with
        {
            SourceIp = ip,
            User = user,
            Excerpt = $"Failed password for {user} from {ip}",
        };

    private static SecurityEvent Request(
        string type,
        DateTimeOffset at,
        string ip,
        string path,
        int status,
        string agent = Browser,
        string query = "") => Event(type, at) with
        {
            SourceIp = ip,
            Target = path,
            Excerpt = Text($"GET {path}{query} {status} \"{agent}\""),
        };

    private static SecurityEvent Event(string type, DateTimeOffset at)
    {
        var id = Guid.CreateVersion7();

        return new SecurityEvent
        {
            Id = id,
            Type = type,
            OccurredAtUtc = at,
            ObservedAtUtc = at,
            Source = string.Empty,
            SourceRef = id.ToString(),
            Host = string.Empty,
        };
    }

    private DemoBatch Create(string source, IEnumerable<SecurityEvent> events) => new(
        new EventSource(machine.Id, source),
        [.. events.Select(e => e with { SensorId = machine.Id, Host = machine.Name, Source = source })]);
}

/// <param name="Source">Where the events were read.</param>
/// <param name="Events">In the order in which they happened.</param>
internal sealed record DemoBatch(EventSource Source, IReadOnlyList<SecurityEvent> Events)
{
    public DateTimeOffset StartedAt => Events[0].OccurredAtUtc;
}
