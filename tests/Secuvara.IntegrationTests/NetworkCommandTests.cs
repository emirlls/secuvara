using System.Globalization;
using System.Text.Json;
using Secuvara.Cli;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

public sealed class NetworkCommandTests : IAsyncLifetime
{
    private const string Gateway = "192.168.1.1";
    private const string Router = "00:00:5e:00:01:01";

    private readonly TestEndpoint _test = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private RunningServer _server = null!;

    public NetworkCommandTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _server = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);
        await new SensorGateway.SensorGatewayClient(channel).ReportNetworkAsync(
            new ReportNetworkRequest
            {
                Host = "server-1",
                Neighbors = { new Neighbor { Interface = "eth0", Address = Gateway, Mac = Router, IsGateway = true } },
            },
            cancellationToken: Token);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _output.Dispose();
        _error.Dispose();
        _test.Dispose();
    }

    [Fact]
    public async Task Approves_and_withdraws_a_gateway()
    {
        Assert.Contains("Awaiting approval", await ShowAsync(), StringComparison.Ordinal);

        Assert.Equal(ExitCode.Success, await RunAsync("network", "approve", Gateway, Router));
        Assert.Contains("Approved", await ShowAsync(), StringComparison.Ordinal);

        Assert.Equal(ExitCode.Success, await RunAsync("network", "revoke", Gateway, Router));
        Assert.Contains("Awaiting approval", await ShowAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Says_what_is_wrong_with_an_approval()
    {
        Assert.Equal(ExitCode.InvalidValue, await RunAsync("network", "approve", Gateway, "nonsense"));
        Assert.Equal(ExitCode.NotFound, await RunAsync("network", "approve", "192.168.1.77", Router));
        Assert.Equal(ExitCode.NotFound, await RunAsync("network", "revoke", Gateway, Router));
        Assert.NotEmpty(_error.ToString());
    }

    [Fact]
    public async Task Shows_the_network_as_json()
    {
        await RunAsync("network", "approve", Gateway, Router);

        var json = JsonDocument.Parse(await ShowAsync("--json")).RootElement;

        Assert.Equal("approved", json.GetProperty("devices")[0].GetProperty("gateway").GetString());
        Assert.Equal(Router, json.GetProperty("approvals")[0].GetProperty("mac").GetString());
    }

    private async Task<string> ShowAsync(params string[] options)
    {
        _output.GetStringBuilder().Clear();
        Assert.Equal(ExitCode.Success, await RunAsync(["network", "show", .. options]));
        return _output.ToString();
    }

    private Task<int> RunAsync(params string[] args) =>
        CommandLine.RunAsync(args, _test.Endpoint, _output, _error, Token);
}
