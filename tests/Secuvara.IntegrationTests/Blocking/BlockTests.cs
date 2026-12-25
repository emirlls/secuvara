using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Application.Access;
using Secuvara.Cli;
using Secuvara.Cli.Services;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.IntegrationTests.Panel;
using Secuvara.Sensor;
using Secuvara.Sensor.Blocking;
using BlockedAddress = Secuvara.Sensor.Blocking.BlockedAddress;

namespace Secuvara.IntegrationTests.Blocking;

/// <summary>From the decision in the panel to the firewall of a machine and back.</summary>
public sealed class BlockTests : PanelTestBase
{
    private const string Blocks = "/api/blocks";
    private const string Attacker = "203.0.113.7";

    private readonly FakeFirewall _firewall = new();

    public BlockTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    [Fact]
    public async Task An_analyst_blocks_an_address_and_a_machine_obeys()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "analyst", UserRole.Analyst);
        using var sensor = await StartSensorAsync(isAllowed: true);

        await BlockAsync(analyst, HttpStatusCode.NoContent, Attacker);
        await WaitAsync(async () => (await FindMachinesAsync(analyst)).Length == 1);
        Assert.Equal([Attacker], _firewall.Refused);

        await analyst.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Blocks}/{Attacker}");
        await WaitAsync(() => Task.FromResult(_firewall.Refused.Length == 0));

        var audit = (await administrator.GetAsync("/api/audit")).ToString();
        Assert.Contains("address.blocked", audit, StringComparison.Ordinal);
        Assert.Contains("address.unblocked", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sensor_that_stops_refuses_nobody()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var sensor = await StartSensorAsync(isAllowed: true);
        await BlockAsync(administrator, HttpStatusCode.NoContent, Attacker);
        await WaitAsync(() => Task.FromResult(_firewall.Refused.Length == 1));

        await sensor.StopAsync(Token);

        Assert.Empty(_firewall.Refused);
    }

    [Fact]
    public async Task A_machine_that_does_not_allow_it_is_not_said_to_block()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var sensor = await StartSensorAsync(isAllowed: false);
        Assert.Contains("no machine allows it", await RunAsync(ExitCode.Success, "block", "add", Attacker), StringComparison.Ordinal);

        await WaitAsync(async () =>
            (await administrator.GetAsync(Blocks)).GetProperty("machines")[0].GetProperty("sensor").GetString() == "connected");

        Assert.Equal("notAllowed", (await administrator.GetAsync(Blocks)).GetProperty("machines")[0].GetProperty("state").GetString());
        Assert.Empty(await FindMachinesAsync(administrator));
    }

    [Fact]
    public async Task Viewers_cannot_block()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);

        await viewer.ExpectAsync(HttpStatusCode.OK, HttpMethod.Get, Blocks);
        await BlockAsync(viewer, HttpStatusCode.Forbidden, Attacker);
        await viewer.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Delete, $"{Blocks}/{Attacker}");
    }

    [Theory]
    [InlineData("nonsense", 24)]
    [InlineData("203.0.113.0/24", 24)]
    [InlineData("42", 24)]
    [InlineData(Attacker, 0)]
    [InlineData(Attacker, 721)]
    [InlineData(Attacker, int.MaxValue)]
    [InlineData("10.0.0.5", 24)]
    [InlineData("::ffff:192.168.0.5", 24)]
    public async Task Refuses_what_would_do_harm(string address, int hours)
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);

        await BlockAsync(administrator, HttpStatusCode.BadRequest, address, hours);
    }

    [Fact]
    public async Task What_somebody_trusts_is_not_blocked()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync(ExitCode.Success, "config", "set", "web.trustedProxies", "203.0.113.0/28");

        await RunAsync(ExitCode.InvalidValue, "block", "add", Attacker);
        await RunAsync(ExitCode.Success, "block", "add", "203.0.113.16");
    }

    // On a rented server, the gateway has a public address. Without it, the machine is cut off.
    [Fact]
    public async Task A_gateway_is_not_blocked()
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        await new SensorGateway.SensorGatewayClient(channel).ReportNetworkAsync(
            new ReportNetworkRequest
            {
                Host = "server-1",
                Neighbors =
                {
                    new Neighbor { Interface = "eth0", Address = "203.0.113.1", Mac = "00:00:5e:00:53:01", IsGateway = true },
                    new Neighbor { Interface = "eth0", Address = Attacker, Mac = "00:00:5e:00:53:02" },
                },
            },
            cancellationToken: Token);

        await RunAsync(ExitCode.InvalidValue, "block", "add", "203.0.113.1");
        await RunAsync(ExitCode.Success, "block", "add", Attacker);
    }

    [Fact]
    public async Task The_command_line_lists_and_removes_blocks()
    {
        await RunAsync(ExitCode.Success, "block", "add", "::ffff:203.0.113.7", "--hours", "2");
        await RunAsync(ExitCode.Success, "block", "add", Attacker, "--hours", "3");

        var block = Assert.Single(JsonDocument.Parse(await RunAsync(ExitCode.Success, "block", "list", "--json"))
            .RootElement.GetProperty("blocks").EnumerateArray());
        Assert.Equal(Attacker, block.GetProperty("address").GetString());
        Assert.InRange(block.GetProperty("expiresAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddHours(2.9), DateTimeOffset.UtcNow.AddHours(3.1));

        await RunAsync(ExitCode.Success, "block", "remove", Attacker);
        await RunAsync(ExitCode.NotFound, "block", "remove", Attacker);
    }

    [Fact]
    public async Task An_administrator_of_a_machine_allows_it_and_takes_that_back()
    {
        var folder = Directory.CreateTempSubdirectory("scv-");
        var consent = Path.Combine(folder.FullName, "blocking-allowed");
        var services = new FakeServices();
        var machine = LocalMachine.Current with { Services = services, BlockingConsentFile = consent, ReadLine = _ => null };

        try
        {
            await RunAsync(ExitCode.Canceled, machine, "block", "enable");
            Assert.False(File.Exists(consent));

            await RunAsync(ExitCode.Success, machine, "block", "enable", "--yes");
            Assert.True(File.Exists(consent));

            await RunAsync(ExitCode.Success, machine, "block", "disable");
            Assert.False(File.Exists(consent));
            Assert.Equal(["allow", "stop", "start", "stop", "deny", "start"], services.Changes);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static Task BlockAsync(PanelClient client, HttpStatusCode expected, string address, int hours = 24) =>
        client.ExpectAsync(expected, HttpMethod.Post, Blocks, new { address, hours, incidentId = (long?)null });

    private static async Task<string[]> FindMachinesAsync(PanelClient client) =>
        [.. (await client.GetAsync(Blocks)).GetProperty("blocks")[0].GetProperty("machines").EnumerateArray().Select(name => name.GetString()!)];

    private static async Task WaitAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }

    private async Task<IHost> StartSensorAsync(bool isAllowed)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Services.AddSensor(() => IpcChannel.Create(Endpoint.Endpoint));

        if (isAllowed)
        {
            builder.Services.AddSingleton<IAddressFirewall>(_firewall);
        }

        var host = builder.Build();
        await host.StartAsync(Token);
        return host;
    }

    private Task<string> RunAsync(int exitCode, params string[] args) => RunAsync(exitCode, LocalMachine.Current, args);

    private async Task<string> RunAsync(int exitCode, LocalMachine machine, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var actual = await CommandLine.RunAsync(args, Endpoint.Endpoint, output, error, Token, machine);

        Assert.True(exitCode == actual, $"{actual}: {error}");
        return output.ToString();
    }

    private sealed class FakeFirewall : IAddressFirewall
    {
        private readonly ConcurrentQueue<string[]> _calls = [];

        public string[] Refused => _calls.LastOrDefault() ?? [];

        public Task ApplyAsync(IReadOnlyList<BlockedAddress> blocked, CancellationToken cancellationToken)
        {
            _calls.Enqueue([.. blocked.Select(b => b.Address.ToString())]);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeServices : IServiceControl
    {
        public List<string> Changes { get; } = [];

        public bool IsRunning(string service) => true;

        public void Start(string service) => Add("start", service);

        public void Stop(string service) => Add("stop", service);

        public void AllowConnection(string service, string host) => throw new NotSupportedException();

        public void DenyConnections(string service) => throw new NotSupportedException();

        public void AllowBlocking(string service) => Add("allow", service);

        public void DenyBlocking(string service) => Add("deny", service);

        private void Add(string change, string service)
        {
            Assert.Equal(ServiceNames.Sensor, service);
            Changes.Add(change);
        }
    }
}
