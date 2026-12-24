using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Secuvara.Application.Access;
using Secuvara.Application.Incidents;
using Secuvara.Application.Network;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;
using Secuvara.Sensor;
using Secuvara.Server;
using Secuvara.Server.Sensors;

namespace Secuvara.IntegrationTests;

public sealed class RemoteSensorTests : IAsyncLifetime
{
    private static readonly Actor s_admin = new("admin");

    private readonly TestEndpoint _test = new();
    private RunningServer _server = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _server = await RunningServer.StartAsync(_test, sensors: RemoteMachine.Listener);

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _test.Dispose();
    }

    [Fact]
    public async Task What_a_joined_sensor_reports_carries_the_name_it_was_given()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");

        await web.ReportFailuresAsync(10, host: Environment.MachineName);

        var details = await FindIncidentAsync(1);
        Assert.Equal(["web-1"], details.Incident.Hosts);
        Assert.All(details.Evidence, evidence => Assert.Equal("web-1", evidence.Host));
    }

    [Fact]
    public async Task A_time_in_the_future_becomes_now()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");

        await web.ReportFailuresAsync(10, at: DateTime.UtcNow.AddYears(1));

        Assert.True((await FindIncidentAsync(1)).Incident.LastSeenAtUtc <= DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task A_code_works_once()
    {
        var code = RemoteMachine.Invite(_server, "web-1");
        RemoteMachine.Invite(_server, "web-2");
        using var first = RemoteMachine.CreateStranger(_server);
        using var second = RemoteMachine.CreateStranger(_server);
        await first.JoinAsync(code);

        await AssertFailsAsync(StatusCode.PermissionDenied, () => second.JoinAsync(code));
    }

    [Fact]
    public async Task Of_two_machines_with_the_same_code_only_one_joins()
    {
        var code = RemoteMachine.Invite(_server, "web-1");
        var machines = Enumerable.Range(0, 8).Select(_ => RemoteMachine.CreateStranger(_server)).ToList();

        var results = await Task.WhenAll(machines.Select(async machine =>
        {
            try
            {
                await machine.JoinAsync(code);
                return true;
            }
            catch (RpcException)
            {
                return false;
            }
        }));
        machines.ForEach(machine => machine.Dispose());

        Assert.Single(results, joined => joined);
        Assert.Single(_server.GetService<SensorDirectory>().Joined);
    }

    [Fact]
    public async Task A_stranger_cannot_even_connect()
    {
        using var stranger = RemoteMachine.CreateStranger(_server);

        await Assert.ThrowsAsync<RpcException>(() => HeartbeatAsync(stranger));

        Assert.Single(_server.GetService<SensorDirectory>().GetMachines());
    }

    [Fact]
    public async Task While_a_machine_may_join_a_stranger_still_cannot_report()
    {
        RemoteMachine.Invite(_server, "web-1");
        using var stranger = RemoteMachine.CreateStranger(_server);

        await AssertFailsAsync(StatusCode.Unauthenticated, () => HeartbeatAsync(stranger));
        await AssertFailsAsync(StatusCode.Unauthenticated, () => stranger.ReportFailuresAsync(10));
        await AssertFailsAsync(StatusCode.Unauthenticated, async () =>
            await stranger.Gateway.GetPositionAsync(new GetPositionRequest { Source = "journal/sshd" }, cancellationToken: Token));
        await AssertFailsAsync(StatusCode.Unauthenticated, async () =>
            await stranger.Gateway.ReportNetworkAsync(new ReportNetworkRequest(), cancellationToken: Token));
    }

    [Fact]
    public async Task A_code_is_not_shown_to_a_server_with_another_certificate()
    {
        var code = RemoteMachine.Invite(_server, "web-1");
        using var deceived = RemoteMachine.CreateStranger(_server, expectedFingerprint: new string('0', 64));
        await Assert.ThrowsAsync<RpcException>(() => deceived.JoinAsync(code));

        // It would be used up otherwise.
        using var machine = RemoteMachine.CreateStranger(_server);
        Assert.Equal("web-1", await machine.JoinAsync(code));
    }

    [Fact]
    public async Task A_revoked_sensor_is_refused_on_the_connection_it_already_has()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        await HeartbeatAsync(web);
        await web.ReportFailuresAsync(10);

        Assert.True(await _server.GetService<SensorAdministration>().RevokeAsync(s_admin, FindId("web-1"), Token));

        await AssertFailsAsync(StatusCode.Unauthenticated, () => HeartbeatAsync(web));
        Assert.Single(_server.GetService<SensorDirectory>().GetMachines());
        Assert.Equal(["web-1"], (await FindIncidentAsync(1)).Incident.Hosts);
    }

    [Fact]
    public async Task A_joined_sensor_can_only_report()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        var management = new Management.ManagementClient(web.Channel);

        await AssertFailsAsync(StatusCode.Unimplemented, async () =>
            await management.GetStatusAsync(new GetStatusRequest(), cancellationToken: Token));
        await AssertFailsAsync(StatusCode.Unimplemented, async () =>
            await management.CreateSetupCodeAsync(new CreateSetupCodeRequest(), cancellationToken: Token));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/session")]
    [InlineData("/index.html")]
    public async Task The_panel_does_not_exist_where_sensors_connect(string path)
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        using var identity = PinnedCertificate.Load(web.Connection.Identity);
        using var handler = new SocketsHttpHandler();
        handler.SslOptions.LocalCertificateSelectionCallback = (_, _, _, _, _) => identity;
        handler.SslOptions.RemoteCertificateValidationCallback =
            (_, certificate, _, _) => PinnedCertificate.FingerprintOf(certificate!) == web.Connection.ServerFingerprint;
        using var client = new HttpClient(handler)
        {
            DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };

        using var response = await client.GetAsync(new Uri(_server.SensorAddress!, path), Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Otherwise a local program could take part without a certificate, or use up somebody's code.
    [Fact]
    public async Task Joining_does_not_exist_on_the_local_endpoint()
    {
        using var channel = IpcChannel.Create(_test.Endpoint);

        await AssertFailsAsync(StatusCode.Unimplemented, async () =>
            await new SensorEnrollment.SensorEnrollmentClient(channel).JoinAsync(
                new JoinRequest(), cancellationToken: Token));
    }

    [Fact]
    public async Task Failures_on_two_machines_do_not_add_up_but_an_attack_on_both_is_one_incident()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        using var database = await RemoteMachine.JoinAsync(_server, "db-1");

        await web.ReportFailuresAsync(9);
        await database.ReportFailuresAsync(9);
        Assert.Null(await _server.GetService<IIncidentReader>().FindAsync(1, Token));

        await web.ReportFailuresAsync(1);
        await database.ReportFailuresAsync(1);
        Assert.Equal(["db-1", "web-1"], (await FindIncidentAsync(1)).Incident.Hosts.Order());
        Assert.Null(await _server.GetService<IIncidentReader>().FindAsync(2, Token));
    }

    [Fact]
    public async Task Every_sensor_has_its_own_position()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        using var database = await RemoteMachine.JoinAsync(_server, "db-1");

        await web.ReportFailuresAsync(1);

        Assert.True((await PositionAsync(web)).HasPosition);
        Assert.False((await PositionAsync(database)).HasPosition);
    }

    [Fact]
    public async Task A_sensor_that_asks_too_often_has_to_wait_but_the_others_do_not()
    {
        using var noisy = await RemoteMachine.JoinAsync(_server, "noisy");
        using var quiet = await RemoteMachine.JoinAsync(_server, "quiet");
        var watch = Stopwatch.StartNew();
        var flood = Task.WhenAll(Enumerable.Range(0, 180).Select(_ => PositionAsync(noisy)));

        await HeartbeatAsync(quiet);
        Assert.False(flood.IsCompleted);
        await flood;

        // 100 at once, then 20 per second.
        Assert.True(watch.Elapsed > TimeSpan.FromSeconds(2), $"It only took {watch.Elapsed}.");
    }

    // A few kilobytes could otherwise become gigabytes in the memory of the server.
    [Fact]
    public async Task A_message_that_unpacks_to_too_much_is_refused()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        var request = new GetPositionRequest { Source = new string('a', 8 * 1024 * 1024) };

        await AssertFailsAsync(StatusCode.ResourceExhausted, async () => await web.Gateway.GetPositionAsync(
            request, new Metadata { { "grpc-internal-encoding-request", "gzip" } }, cancellationToken: Token));
    }

    [Fact]
    public async Task One_address_cannot_open_every_connection()
    {
        var clients = new List<TcpClient>();

        try
        {
            for (var i = 0; i < 101; i++)
            {
                var client = new TcpClient();
                clients.Add(client);

                try
                {
                    await client.ConnectAsync(IPAddress.Loopback, _server.SensorAddress!.Port, Token);
                }
                catch (SocketException exception) when (i == 100 && exception.SocketErrorCode == SocketError.ConnectionReset)
                {
                    // The server refused it before this side knew that it was connected.
                    return;
                }
            }

            // Which one is refused depends on the order in which the server gets to them.
            var closed = clients.Select(IsClosedAsync).ToList();
            Assert.True(await await Task.WhenAny(closed));
        }
        finally
        {
            clients.ForEach(client => client.Dispose());
        }

        static async Task<bool> IsClosedAsync(TcpClient client)
        {
            try
            {
                return await client.GetStream().ReadAsync(new byte[1], Token) == 0;
            }
            catch (IOException)
            {
                return true;
            }
        }
    }

    [Fact]
    public async Task Joined_sensors_are_still_known_after_a_restart()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        var fingerprint = _server.GetService<ServerIdentity>().Fingerprint;
        await _server.DisposeAsync();
        _server = await RunningServer.StartAsync(_test, sensors: RemoteMachine.Listener);

        Assert.Equal(fingerprint, _server.GetService<ServerIdentity>().Fingerprint);
        Assert.Equal("web-1", Assert.Single(_server.GetService<SensorDirectory>().Joined).Name);
    }

    [Fact]
    public async Task A_wrong_clock_is_noticed()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");

        await HeartbeatAsync(web, DateTime.UtcNow.AddHours(-2));

        var difference = (await StatusAsync()).Joined.Single().Status.ClockDifference.ToTimeSpan();
        Assert.Equal(-2, difference.TotalHours, tolerance: 0.1);
    }

    [Fact]
    public async Task The_real_sensor_connects_over_the_network()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Services.AddSensor(() => RemoteChannel.Create(web.Connection));
        using var sensor = builder.Build();
        await sensor.StartAsync(Token);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        while ((await StatusAsync()).Joined.Single().Status.Connection != SensorConnection.Connected)
        {
            await Task.Delay(50, timeout.Token);
        }

        await sensor.StopAsync(Token);
    }

    [Fact]
    public async Task Approving_a_gateway_counts_for_the_machine_that_sees_it()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        await web.Gateway.ReportNetworkAsync(
            new ReportNetworkRequest
            {
                Neighbors = { new Neighbor { Interface = "eth0", Address = "10.1.0.1", Mac = "00:00:5e:00:01:01", IsGateway = true } },
            },
            cancellationToken: Token);
        var network = _server.GetService<NetworkMonitor>();

        Assert.Equal(ApprovalResult.UnknownGateway, await network.ApproveAsync(s_admin, 0, "10.1.0.1", "00:00:5e:00:01:01", Token));
        Assert.Equal(
            ApprovalResult.Saved,
            await network.ApproveAsync(s_admin, FindId("web-1"), "10.1.0.1", "00:00:5e:00:01:01", Token));
    }

    [Fact]
    public async Task By_default_nobody_can_connect_or_join()
    {
        using var test = new TestEndpoint();
        await using var server = await RunningServer.StartAsync(test);

        Assert.Null(server.SensorAddress);
        Assert.Equal(Server.Sensors.JoinCodeError.NotListening, server.GetService<JoinCodes>().Create(s_admin, "web-1").Error);
    }

    [Fact]
    public async Task A_name_belongs_to_one_machine()
    {
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");
        var codes = _server.GetService<JoinCodes>();

        Assert.Equal(Server.Sensors.JoinCodeError.NameTaken, codes.Create(s_admin, "WEB-1").Error);
        Assert.Equal(Server.Sensors.JoinCodeError.NameTaken, codes.Create(s_admin, Environment.MachineName).Error);
        Assert.Equal(Server.Sensors.JoinCodeError.InvalidName, codes.Create(s_admin, "web 1\n").Error);
    }

    [Fact]
    public async Task A_joined_machine_has_a_server_that_does_nothing()
    {
        var path = Path.Combine(_test.DataDirectory, "sensor-connection.json");
        Assert.False(JoinedMachine.IsThis(path));
        await File.WriteAllTextAsync(path, "{}", Token);
        Assert.True(JoinedMachine.IsThis(path));

        using var idle = JoinedMachine.CreateIdleHost([]);
        await idle.StartAsync(Token);
        await idle.StopAsync(Token);
    }

    private long FindId(string name) => _server.GetService<SensorDirectory>().FindId(name)!.Value;

    private async Task<Application.Incidents.IncidentDetails> FindIncidentAsync(long id) =>
        (await _server.GetService<IIncidentReader>().FindAsync(id, Token))!;

    private async Task<GetStatusReply> StatusAsync()
    {
        using var channel = IpcChannel.Create(_test.Endpoint);
        return await new Management.ManagementClient(channel).GetStatusAsync(new GetStatusRequest(), cancellationToken: Token);
    }

    private static async Task HeartbeatAsync(RemoteMachine machine, DateTime? sentAt = null) =>
        await machine.Gateway.SendHeartbeatAsync(
            new HeartbeatRequest { SensorVersion = "1.2.3", SentAt = (sentAt ?? DateTime.UtcNow).ToTimestamp() },
            cancellationToken: Token);

    private static async Task<GetPositionReply> PositionAsync(RemoteMachine machine) =>
        await machine.Gateway.GetPositionAsync(new GetPositionRequest { Source = "journal/sshd" }, cancellationToken: Token);

    private static async Task AssertFailsAsync(StatusCode expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RpcException>(call)).StatusCode);
}
