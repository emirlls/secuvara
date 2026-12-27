using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Secuvara.Cli;
using Secuvara.Contracts.Startup;
using Secuvara.IntegrationTests.Panel;
using Secuvara.Server.Workers;

namespace Secuvara.IntegrationTests.Devices;

/// <summary>The whole server, against somebody who sends messages like a router does.</summary>
public sealed class DeviceTests : IAsyncLifetime
{
    private readonly TestEndpoint _test = new();
    private readonly UdpClient _router = new(new IPEndPoint(IPAddress.Loopback, 0));
    private RunningServer _server = null!;
    private PanelClient _administrator = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public DeviceTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    public async ValueTask InitializeAsync()
    {
        _server = await RunningServer.StartAsync(_test, devices: Listen("127.0.0.1"));
        _administrator = await PanelClient.SetUpAdministratorAsync(_server);
        _router.Connect(IPAddress.Loopback, await _server.GetService<DeviceWorker>().Port);
    }

    public async ValueTask DisposeAsync()
    {
        _administrator.Dispose();
        _router.Dispose();
        await _server.DisposeAsync();
        _test.Dispose();
    }

    [Fact]
    public async Task A_scan_that_a_router_refused_becomes_an_incident()
    {
        Assert.Contains("router (127.0.0.1): No message", await GetStatusAsync(), StringComparison.Ordinal);

        for (var port = 20; port < 30; port++)
        {
            await SendAsync($"<4>Dec 27 10:00:00 gw kernel: DROP wan in: IN=eth1 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=40000 DPT={port} SYN");
        }

        await WaitForIncidentsAsync(1);
        var alert = (await _administrator.GetAsync("/api/incidents/1")).GetProperty("alerts")[0];
        Assert.Equal("SCAN-001", alert.GetProperty("ruleId").GetString());
        Assert.Contains("router", (await _administrator.GetAsync("/api/incidents/1")).ToString(), StringComparison.Ordinal);

        var device = (await _administrator.GetAsync("/api/coverage")).GetProperty("devices")[0];
        Assert.Equal("router", device.GetProperty("name").GetString());
        Assert.True(device.GetProperty("canArrive").GetBoolean());
        Assert.NotEqual(default, device.GetProperty("lastMessageAt").GetDateTimeOffset());
        Assert.Contains("router (127.0.0.1): last message", await GetStatusAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Guessed_passwords_become_an_incident_even_when_the_messages_are_equal()
    {
        // Noise must not stop it.
        await _router.SendAsync(new byte[] { 0xFF, 0x00, 0x1B }, Token);
        await _router.SendAsync(Array.Empty<byte>(), Token);

        for (var i = 0; i < 10; i++)
        {
            await SendAsync("<28>MikroTik system,error,critical login failure for user admin from 203.0.113.7 via ssh");
        }

        await WaitForIncidentsAsync(1);
        Assert.Equal(
            "AUTH-001",
            (await _administrator.GetAsync("/api/incidents/1")).GetProperty("alerts")[0].GetProperty("ruleId").GetString());
    }

    [Fact]
    public async Task Messages_of_unlisted_devices_are_ignored()
    {
        using var test = new TestEndpoint();
        await using var other = await RunningServer.StartAsync(test, devices: Listen("192.0.2.1"));
        using var administrator = await PanelClient.SetUpAdministratorAsync(other);
        using var stranger = new UdpClient();
        stranger.Connect(IPAddress.Loopback, await other.GetService<DeviceWorker>().Port);

        for (var i = 0; i < 20; i++)
        {
            await stranger.SendAsync(Encoding.UTF8.GetBytes("login failure for user admin from 203.0.113.7 via ssh"), Token);
        }

        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        Assert.Equal(0, (await administrator.GetAsync("/api/incidents")).GetProperty("total").GetInt32());
        Assert.Equal(
            System.Text.Json.JsonValueKind.Null,
            (await administrator.GetAsync("/api/coverage")).GetProperty("devices")[0].GetProperty("lastMessageAt").ValueKind);
    }

    [Fact]
    public async Task The_server_starts_even_when_the_port_is_taken()
    {
        using var test = new TestEndpoint();
        await using var other = await RunningServer.StartAsync(test, devices: Listen("127.0.0.1") with
        {
            Port = await _server.GetService<DeviceWorker>().Port,
        });
        using var administrator = await PanelClient.SetUpAdministratorAsync(other);

        Assert.False((await administrator.GetAsync("/api/coverage"))
            .GetProperty("devices")[0].GetProperty("canArrive").GetBoolean());
    }

    private static DeviceListenerOptions Listen(string device) => new()
    {
        Address = "127.0.0.1",
        Port = 0,
        From = [new DeviceOptions { Address = device, Name = "router" }],
    };

    private async Task SendAsync(string message) => await _router.SendAsync(Encoding.UTF8.GetBytes(message), Token);

    private async Task WaitForIncidentsAsync(int count)
    {
        for (var i = 0; i < 100; i++)
        {
            if ((await _administrator.GetAsync("/api/incidents")).GetProperty("total").GetInt32() == count)
            {
                return;
            }

            await Task.Delay(100, Token);
        }

        Assert.Fail("No incident was opened.");
    }

    private async Task<string> GetStatusAsync()
    {
        using var output = new StringWriter();
        Assert.Equal(ExitCode.Success, await CommandLine.RunAsync(["status"], _test.Endpoint, output, output, Token));
        return output.ToString();
    }
}
