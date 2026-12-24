using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor;

namespace Secuvara.IntegrationTests;

public sealed class HeartbeatWorkerTests : IDisposable
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

    private readonly TestEndpoint _test = new();

    public void Dispose() => _test.Dispose();

    [Fact]
    public async Task The_sensor_reports_to_a_running_server()
    {
        await using var server = await RunningServer.StartAsync(_test);
        using var sensor = await StartSensorAsync();

        await WaitUntilConnectedAsync();
    }

    [Fact]
    public async Task The_sensor_keeps_trying_until_the_server_starts()
    {
        using var sensor = await StartSensorAsync();
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        await using var server = await RunningServer.StartAsync(_test);

        await WaitUntilConnectedAsync();
    }

    [Fact]
    public async Task The_sensor_stops_promptly_while_the_server_is_unreachable()
    {
        using var sensor = await StartSensorAsync();

        await sensor.StopAsync(TestContext.Current.CancellationToken).WaitAsync(
            TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    private async Task<IHost> StartSensorAsync()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Services.AddSensor(() => IpcChannel.Create(_test.Endpoint));
        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        return host;
    }

    private async Task WaitUntilConnectedAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(s_timeout);
        using var channel = IpcChannel.Create(_test.Endpoint);
        var client = new Management.ManagementClient(channel);

        while (true)
        {
            var status = await client.GetStatusAsync(new GetStatusRequest(), cancellationToken: timeout.Token);
            if (status.Sensor.Connection == SensorConnection.Connected)
            {
                return;
            }

            await Task.Delay(100, timeout.Token);
        }
    }
}
