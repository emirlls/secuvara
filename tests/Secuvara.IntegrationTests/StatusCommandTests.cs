using System.Globalization;
using System.Text.Json;
using Secuvara.Cli;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

public sealed class StatusCommandTests : IDisposable
{
    private readonly TestEndpoint _test = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    public StatusCommandTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        _output.Dispose();
        _error.Dispose();
        _test.Dispose();
    }

    [Fact]
    public async Task Fails_with_a_message_when_the_server_is_not_running()
    {
        var exitCode = await RunAsync("status");

        Assert.Equal(ExitCode.ServiceUnavailable, exitCode);
        Assert.Empty(_output.ToString());
        Assert.NotEmpty(_error.ToString());
    }

    [Fact]
    public async Task Json_output_stays_valid_when_the_server_is_not_running()
    {
        var exitCode = await RunAsync("status", "--json");

        Assert.Equal(ExitCode.ServiceUnavailable, exitCode);
        var json = JsonDocument.Parse(_output.ToString()).RootElement;
        Assert.Equal("unreachable", json.GetProperty("server").GetProperty("state").GetString());
        Assert.Equal("unknown", json.GetProperty("sensor").GetProperty("state").GetString());
    }

    [Fact]
    public async Task Shows_the_server_and_a_sensor_that_never_connected()
    {
        await using var server = await RunningServer.StartAsync(_test.Endpoint);

        var exitCode = await RunAsync("status");

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Contains("Running", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Never connected", _output.ToString(), StringComparison.Ordinal);
        Assert.Empty(_error.ToString());
    }

    [Fact]
    public async Task Json_output_describes_a_connected_sensor()
    {
        await using var server = await RunningServer.StartAsync(_test.Endpoint);
        await SendHeartbeatAsync("1.2.3");

        var exitCode = await RunAsync("status", "--json");

        Assert.Equal(ExitCode.Success, exitCode);
        var json = JsonDocument.Parse(_output.ToString()).RootElement;
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("running", json.GetProperty("server").GetProperty("state").GetString());
        var sensor = json.GetProperty("sensor");
        Assert.Equal("connected", sensor.GetProperty("state").GetString());
        Assert.Equal("1.2.3", sensor.GetProperty("version").GetString());
        Assert.Equal(TimeSpan.Zero, sensor.GetProperty("lastSeenAtUtc").GetDateTimeOffset().Offset);
    }

    [Fact]
    public async Task Speaks_turkish_when_the_system_does()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
        await using var server = await RunningServer.StartAsync(_test.Endpoint);

        await RunAsync("status");

        Assert.Contains("Çalışıyor", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("status", "--nonsense")]
    public async Task Wrong_usage_has_its_own_exit_code(params string[] args)
    {
        var exitCode = await RunAsync(args);

        Assert.Equal(ExitCode.InvalidUsage, exitCode);
        Assert.Empty(_output.ToString());
        Assert.NotEmpty(_error.ToString());
    }

    private Task<int> RunAsync(params string[] args) =>
        CommandLine.RunAsync(args, _test.Endpoint, _output, _error, TestContext.Current.CancellationToken);

    private async Task SendHeartbeatAsync(string version)
    {
        using var channel = IpcChannel.Create(_test.Endpoint);
        await new SensorGateway.SensorGatewayClient(channel).SendHeartbeatAsync(
            new HeartbeatRequest { SensorVersion = version },
            cancellationToken: TestContext.Current.CancellationToken);
    }
}
