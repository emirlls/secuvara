using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Blocking;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Network;
using Secuvara.Application.Reports;
using Secuvara.Application.Sensors;
using Secuvara.Application.Testing;
using Secuvara.Application.Threats;
using Secuvara.Application.Users;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;
using Secuvara.Domain.Sensors;
using Secuvara.Domain.Testing;
using Secuvara.Server.Devices;

namespace Secuvara.Server.Demo;

/// <summary>
/// Invents what the demo shows. Only the events are invented: they go through the same rules as
/// real ones, so that the demo shows what Secuvara makes of them.
/// </summary>
internal sealed class DemoData(
    IServiceScopeFactory scopes,
    DemoAccounts accounts,
    ServerInfo server,
    ISensorStore sensorStore,
    SensorAdministration sensors,
    SensorMonitor monitor,
    NetworkMonitor network,
    EventIngestion ingestion,
    IIncidentReader incidents,
    IIncidentActivityStore activities,
    Pentests pentests,
    ThreatListAdministration threatLists,
    AddressBlocks blocks,
    DeviceDirectory devices,
    TimeProvider timeProvider)
{
    private const int Days = 60;
    private const int MaxAttacksPerDay = 4;
    private const string Tester = "203.0.113.250";
    private const string UsualGateway = "00:00:5e:00:53:01";
    private const string OtherGateway = "00:00:5e:00:53:66";

    private static readonly Actor s_administrator = new("admin");

    private IReadOnlyList<DemoMachine> _machines = [DemoMachine.Server];

    /// <summary>Fills the empty database with the last weeks.</summary>
    public async Task CreateHistoryAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var pentestAt = now.AddDays(-12);

        await CreateAccountsAsync(cancellationToken);
        await JoinMachinesAsync(now.AddDays(-Days), cancellationToken);
        await ReportHeartbeatsAsync(_machines, cancellationToken);
        await threatLists.SaveAsync(
            s_administrator, DemoThreatListSource.Name, DemoThreatListSource.Address, cancellationToken);

        // The rules expect events in the order in which they happened.
        foreach (var batch in InventPast(now).Concat(InventPentest(pentestAt)).OrderBy(batch => batch.StartedAt))
        {
            await IngestAsync(batch, cancellationToken);
        }

        await ObserveNetworkAsync(cancellationToken);
        await AllowPentestAsync(pentestAt, cancellationToken);
        await HandleIncidentsAsync(now, cancellationToken);
        await blocks.AddAsync(
            new Actor(DemoAccounts.All[0].Name),
            "198.51.100.23",
            TimeSpan.FromDays(1),
            incidentId: null,
            askedFrom: null,
            cancellationToken);
        await ReportHeartbeatsAsync(cancellationToken);
    }

    /// <summary>Lets all sensors answer but the one that got lost.</summary>
    public Task ReportHeartbeatsAsync(CancellationToken cancellationToken) => ReportHeartbeatsAsync(
        _machines.Where(machine => machine.Name != DemoMachine.Backup), cancellationToken);

    /// <summary>Invents an attack that has just taken place.</summary>
    public Task AttackAsync(CancellationToken cancellationToken) =>
        IngestAsync(InventAttack(Random.Shared, timeProvider.GetUtcNow().AddMinutes(-1)), cancellationToken);

    private async Task CreateAccountsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserAdministration>();

        foreach (var (name, role) in DemoAccounts.All)
        {
            var error = await users.CreateAsync(s_administrator, name, accounts.Password, role, cancellationToken);

            if (error != UserError.None)
            {
                throw new InvalidOperationException($"The account {name} could not be created: {error}.");
            }
        }
    }

    private async Task JoinMachinesAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        foreach (var (name, sources) in DemoMachine.Others)
        {
            // Nobody has such a certificate, and the demo does not listen for sensors anyway.
            var sensor = await sensorStore.AddAsync(
                new JoinedSensor { Name = name, Fingerprint = $"demo:{name}", JoinedAtUtc = at },
                AuditEntry.Create(at, s_administrator, AuditActions.SensorJoined, name),
                cancellationToken);
            _machines = [.. _machines, new DemoMachine(sensor.Id, name, sources)];
        }

        await sensors.LoadAsync(cancellationToken);
    }

    private async Task ReportHeartbeatsAsync(IEnumerable<DemoMachine> machines, CancellationToken cancellationToken)
    {
        DemoDevices.SendMessages(devices, timeProvider.GetUtcNow());

        if (!SoftwareVersion.TryParse(server.Version, out var version))
        {
            throw new InvalidOperationException($"'{server.Version}' is not a version.");
        }

        var refused = (await blocks.ListActiveAsync(cancellationToken)).Select(block => block.Address).ToList();

        foreach (var machine in machines)
        {
            monitor.RecordHeartbeat(
                machine.Id,
                version,
                machine.Sources,
                timeProvider.GetUtcNow(),
                machine.CanBlock ? new SensorBlocking(BlockingState.Working, refused) : null);
        }
    }

    /// <summary>Somebody pretends to be the gateway of the office. Elsewhere it is the usual one.</summary>
    private async Task ObserveNetworkAsync(CancellationToken cancellationToken)
    {
        var gateway = DemoMachine.SeeNetwork(UsualGateway).Single(neighbor => neighbor.IsGateway);

        foreach (var machine in new[] { Find(DemoMachine.Web), Find(DemoMachine.Office) })
        {
            await network.ObserveAsync(
                machine.Id, machine.Name, DemoMachine.SeeNetwork(UsualGateway), cancellationToken);
            await network.ApproveAsync(s_administrator, machine.Id, gateway.Address, gateway.Mac, cancellationToken);
        }

        var office = Find(DemoMachine.Office);
        await network.ObserveAsync(office.Id, office.Name, DemoMachine.SeeNetwork(OtherGateway), cancellationToken);
    }

    private IEnumerable<DemoBatch> InventPast(DateTimeOffset now)
    {
        // The same every time, so that the demo can be explained to others.
        var random = new Random(Seed: 7);
        var database = new DemoAttacks(Find(DemoMachine.Database));

        for (var day = 1; day < Days; day++)
        {
            for (var count = random.Next(MaxAttacksPerDay); count > 0; count--)
            {
                yield return InventAttack(random, now.AddDays(-day).AddMinutes(-random.Next(1200)));
            }
        }

        for (var minutes = 23 * 60; minutes > 0; minutes -= random.Next(5, 60))
        {
            yield return database.Mistype(now.AddMinutes(-minutes), "192.0.2.24", "backup");
        }

        foreach (var batch in new DemoAttacks(Find(DemoMachine.Web)).TakeOver(now.AddHours(-5), "198.51.100.23"))
        {
            yield return batch;
        }

        yield return database.GuessPasswords(now.AddHours(-2), "203.0.113.77", "postgres", succeeds: true);
        yield return database.AddService(now.AddHours(-2).AddMinutes(9), "postgres", "sysupdate.service");
        yield return database.AddKey(now.AddHours(-2).AddMinutes(12), "postgres");

        foreach (var batch in new DemoAttacks(Find(DemoMachine.Office)).StealPasswords(now.AddHours(-8), "203.0.113.140", "accounting"))
        {
            yield return batch;
        }

        yield return DemoDevices.RefuseScan(now.AddHours(-3), "198.51.100.61");
    }

    private DemoBatch InventAttack(Random random, DateTimeOffset at)
    {
        var ip = $"{(random.Next(2) == 0 ? "198.51.100" : "203.0.113")}.{random.Next(100, 250)}";
        var web = new DemoAttacks(Find(DemoMachine.Web));

        return random.Next(10) switch
        {
            0 or 1 => web.ScanPorts(at, ip),
            2 or 3 => web.ScanWebsite(at, ip),
            4 or 5 => web.InjectSql(at, ip),
            6 => web.TraversePaths(at, ip),
            7 => web.FindSecrets(at, ip),
            8 => new DemoAttacks(Find(DemoMachine.Office)).GuessPasswords(at, ip, "administrator"),
            _ => new DemoAttacks(Find(DemoMachine.Database)).GuessPasswords(at, ip, "root"),
        };
    }

    private IEnumerable<DemoBatch> InventPentest(DateTimeOffset at)
    {
        var web = new DemoAttacks(Find(DemoMachine.Web));

        return
        [
            web.ScanPorts(at.AddMinutes(10), Tester),
            web.InjectSql(at.AddMinutes(60), Tester),
            web.GuessPasswords(at.AddMinutes(120), Tester, "deploy"),
        ];
    }

    private async Task AllowPentestAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        var pentest = await pentests.SaveAsync(
            s_administrator,
            id: null,
            new PentestValues("Yearly penetration test", at, at.AddHours(8), [Tester]),
            cancellationToken);

        ActionValues[] actions =
        [
            Act(10, AttackKind.PortScan, "nmap against web-1"),
            Act(60, AttackKind.SqlInjection, "sqlmap against the shop"),
            Act(120, AttackKind.PasswordGuessing, "hydra against SSH"),
            Act(200, AttackKind.Other, "Sent data out through DNS"),
        ];

        await pentests.AddActionsAsync(s_administrator, pentest.Id, actions, cancellationToken);

        ActionValues Act(int minutes, AttackKind kind, string description) =>
            new(at.AddMinutes(minutes), at.AddMinutes(minutes + 5), kind, description);
    }

    /// <summary>Somebody took care of everything but the last days.</summary>
    private async Task HandleIncidentsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var all = await incidents.ListActiveAsync(new ReportPeriod(now.AddDays(-2 * Days), now), cancellationToken);

        foreach (var incident in all.Select(summary => summary.Incident).Where(i => i.LastSeenAtUtc < now.AddDays(-3)))
        {
            var isFalseAlarm = incident.Id % 9 == 0;

            await activities.TryAddAsync(
                new IncidentActivity
                {
                    IncidentId = incident.Id,
                    AtUtc = incident.LastSeenAtUtc.AddHours(3),
                    Author = DemoAccounts.All[0].Name,
                    Assignee = DemoAccounts.All[0].Name,
                    Status = isFalseAlarm ? IncidentStatus.FalsePositive : IncidentStatus.Resolved,
                    Note = isFalseAlarm ? "Our own monitoring." : "Blocked the address in the firewall.",
                },
                cancellationToken);
        }
    }

    private Task IngestAsync(DemoBatch batch, CancellationToken cancellationToken) =>
        ingestion.IngestAsync(batch.Source, position: null, batch.Events, cancellationToken);

    private DemoMachine Find(string name) => _machines.First(machine => machine.Name == name);
}
