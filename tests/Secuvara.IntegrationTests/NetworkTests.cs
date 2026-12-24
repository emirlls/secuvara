using Grpc.Core;
using Grpc.Net.Client;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Incidents;
using Secuvara.Application.Network;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using GatewayState = Secuvara.Domain.Network.GatewayState;
using JoinedSensor = Secuvara.Domain.Sensors.JoinedSensor;

namespace Secuvara.IntegrationTests;

/// <summary>From the neighbor table of a machine to an incident.</summary>
public sealed class NetworkTests : IAsyncLifetime
{
    private const string Gateway = "192.168.1.1";
    private const string Router = "00:00:5e:00:01:01";
    private const string Backup = "00:00:5e:00:01:02";
    private const string Attacker = "66:66:66:66:66:66";

    private static readonly Actor s_admin = Actor.FromCommandLine("test");

    private readonly TestEndpoint _test = new();
    private RunningServer _server = null!;
    private GrpcChannel _channel = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private NetworkMonitor Monitor => _server.GetService<NetworkMonitor>();

    public async ValueTask InitializeAsync() => await StartAsync();

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _test.Dispose();
    }

    [Fact]
    public async Task A_changed_gateway_becomes_an_incident_even_across_a_restart()
    {
        await ReportAsync(Router);
        Assert.Null(await FindAsync());

        await StopAsync();
        await StartAsync();
        await ReportAsync(Attacker);

        var incident = (await FindAsync())!;
        Assert.Equal("ARP-001", Assert.Single(incident.Alerts).RuleId);
        Assert.Equal(Gateway, incident.Incident.SourceIp);
        Assert.Contains(Attacker, Assert.Single(incident.Evidence).Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_approved_backup_raises_no_alarm()
    {
        await ReportAsync(Router);
        Assert.Equal(ApprovalResult.Saved, await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, Gateway, Router, Token));
        Assert.Equal(ApprovalResult.Saved, await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, Gateway, "00-00-5E-00-01-02", Token));

        for (var i = 0; i < 5; i++)
        {
            await ReportAsync(Backup);
            await ReportAsync(Router);
        }

        Assert.Null(await FindAsync());
    }

    [Fact]
    public async Task Approvals_are_audited_with_the_old_and_the_new_value()
    {
        await ReportAsync(Router);
        await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, Gateway, Router, Token);
        await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, Gateway, Backup, Token);
        await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, Gateway, Backup, Token);
        await Monitor.RevokeAsync(s_admin, JoinedSensor.LocalId, Gateway, Router, Token);

        var entries = await _server.GetService<IAuditLog>().ListAsync(beforeId: null, limit: 10, Token);

        Assert.Equal(
            [
                (AuditActions.GatewayRevoked, $"{Router}, {Backup}", Backup),
                (AuditActions.GatewayApproved, Router, $"{Router}, {Backup}"),
                (AuditActions.GatewayApproved, "", Router),
            ],
            entries.Select(entry => (entry.Action, entry.Before ?? "", entry.After ?? "")));
        Assert.All(entries, entry => Assert.Equal(Gateway, entry.Target));
    }

    [Fact]
    public async Task Only_gateways_can_be_approved()
    {
        await ReportAsync(Router);

        Assert.Equal(ApprovalResult.UnknownGateway, await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, "192.168.1.9", Router, Token));
        Assert.Equal(ApprovalResult.InvalidMac, await Monitor.ApproveAsync(s_admin, JoinedSensor.LocalId, Gateway, "nonsense", Token));
        Assert.Equal(ApprovalResult.NotApproved, await Monitor.RevokeAsync(s_admin, JoinedSensor.LocalId, Gateway, Backup, Token));
    }

    [Fact]
    public async Task The_network_shows_every_device_and_its_state()
    {
        await ReportAsync(Router);

        var gateway = Assert.Single((await Monitor.GetAsync(Token)).Devices, device => device.Device.IsGateway);

        Assert.Equal(GatewayState.AwaitingApproval, gateway.State);
    }

    [Theory]
    [InlineData("192.168.1.1", "nonsense")]
    [InlineData("nonsense", Router)]
    [InlineData("2001:db8::1", Router)]
    public async Task Refuses_neighbors_that_make_no_sense(string address, string mac)
    {
        var exception = await Assert.ThrowsAsync<RpcException>(() => SendAsync(
            new Contracts.Ipc.V1.Neighbor { Interface = "eth0", Address = address, Mac = mac }));

        Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
    }

    private async Task StartAsync()
    {
        _server = await RunningServer.StartAsync(_test);
        _channel = IpcChannel.Create(_test.Endpoint);
    }

    private async Task StopAsync()
    {
        _channel.Dispose();
        await _server.DisposeAsync();
    }

    private Task ReportAsync(string gatewayMac) => SendAsync(
        new() { Interface = "eth0", Address = Gateway, Mac = gatewayMac, IsGateway = true },
        new() { Interface = "eth0", Address = "192.168.1.20", Mac = "02:00:00:00:00:20" });

    private async Task SendAsync(params Contracts.Ipc.V1.Neighbor[] neighbors) =>
        await new SensorGateway.SensorGatewayClient(_channel).ReportNetworkAsync(
            new ReportNetworkRequest { Host = "server-1", Neighbors = { neighbors } }, cancellationToken: Token);

    private Task<Application.Incidents.IncidentDetails?> FindAsync() =>
        _server.GetService<IIncidentReader>().FindAsync(1, Token);
}
