using Grpc.Core;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

public sealed class IpcTests : IDisposable
{
    private readonly TestEndpoint _test = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _test.Dispose();

    [Fact]
    public async Task Status_shows_that_no_sensor_has_connected_yet()
    {
        await using var server = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);

        var status = await new Management.ManagementClient(channel)
            .GetStatusAsync(new GetStatusRequest(), cancellationToken: Token);

        Assert.Equal(SensorConnection.NeverConnected, status.Sensor.Connection);
        Assert.False(status.Sensor.HasVersion);
        Assert.Null(status.Sensor.LastSeenAt);
        Assert.NotEmpty(status.Server.Version);
    }

    [Fact]
    public async Task Status_shows_when_the_server_started_and_not_when_it_was_first_asked()
    {
        await using var server = await RunningServer.StartAsync(_test);
        var started = DateTimeOffset.UtcNow;
        using var channel = IpcChannel.Create(_test.Endpoint);

        var status = await new Management.ManagementClient(channel)
            .GetStatusAsync(new GetStatusRequest(), cancellationToken: Token);

        Assert.True(status.Server.StartedAt.ToDateTimeOffset() <= started);
    }

    [Fact]
    public async Task Status_shows_the_sensor_after_its_heartbeat()
    {
        await using var server = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);

        var reply = await new SensorGateway.SensorGatewayClient(channel)
            .SendHeartbeatAsync(new HeartbeatRequest { SensorVersion = "1.2.3" }, cancellationToken: Token);
        var status = await new Management.ManagementClient(channel)
            .GetStatusAsync(new GetStatusRequest(), cancellationToken: Token);

        Assert.True(reply.NextHeartbeatIn.ToTimeSpan() > TimeSpan.Zero);
        Assert.Equal(SensorConnection.Connected, status.Sensor.Connection);
        Assert.Equal("1.2.3", status.Sensor.Version);
    }

    [Fact]
    public async Task Heartbeat_with_an_unsafe_version_is_rejected()
    {
        await using var server = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);

        var exception = await Assert.ThrowsAsync<RpcException>(async () =>
            await new SensorGateway.SensorGatewayClient(channel).SendHeartbeatAsync(
                new HeartbeatRequest { SensorVersion = "\u001b[31m1.0" },
                cancellationToken: Token));

        Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
    }

    [Fact]
    public async Task Oversized_messages_are_rejected()
    {
        await using var server = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);

        var exception = await Assert.ThrowsAsync<RpcException>(async () =>
            await new SensorGateway.SensorGatewayClient(channel).SendHeartbeatAsync(
                new HeartbeatRequest { SensorVersion = new string('1', 2 * 1024 * 1024) },
                cancellationToken: Token));

        Assert.Equal(StatusCode.ResourceExhausted, exception.StatusCode);
    }

    [Fact]
    public async Task A_second_server_cannot_take_over_the_endpoint()
    {
        await using var first = await RunningServer.StartAsync(_test);

        await Assert.ThrowsAnyAsync<IOException>(() => RunningServer.StartAsync(_test));

        using var channel = IpcChannel.Create(_test.Endpoint);
        await new Management.ManagementClient(channel)
            .GetStatusAsync(new GetStatusRequest(), cancellationToken: Token);
    }

    [Fact]
    public async Task The_server_can_be_restarted_on_the_same_endpoint()
    {
        await (await RunningServer.StartAsync(_test)).DisposeAsync();
        await using var second = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);

        await new Management.ManagementClient(channel)
            .GetStatusAsync(new GetStatusRequest(), cancellationToken: Token);
    }
}
