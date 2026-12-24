using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Application.Incidents;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.IntegrationTests;

/// <summary>The sensor and the server together, with a log that the test controls.</summary>
public sealed class LogForwarderTests : IDisposable
{
    private readonly TestEndpoint _test = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _test.Dispose();

    [Fact]
    public async Task Everything_arrives_once_although_the_server_restarts()
    {
        var log = new MemoryLog();
        using var sensor = await StartSensorAsync(log);

        await using (await RunningServer.StartAsync(_test))
        {
            await WaitForAsync(() => log.IsRead);
            log.Write(count: 6);
            await WaitForAsync(async () => await SavedPositionAsync() == "6");
        }

        log.Write(count: 9);
        await using var server = await RunningServer.StartAsync(_test);
        await WaitForAsync(async () => await SavedPositionAsync() == "15");

        var incident = await server.GetService<IIncidentReader>().FindAsync(1, Token);
        Assert.Equal(15, Assert.Single(incident!.Alerts).EventCount);
    }

    [Fact]
    public async Task Very_long_text_does_not_block_the_sensor()
    {
        var log = new MemoryLog(user: new string('x', 100_000));
        await using var server = await RunningServer.StartAsync(_test);
        using var sensor = await StartSensorAsync(log);
        await WaitForAsync(() => log.IsRead);

        log.Write(count: 200);

        await WaitForAsync(async () => await SavedPositionAsync() == "200");
    }

    [Fact]
    public async Task The_status_names_a_source_that_cannot_be_read()
    {
        await using var server = await RunningServer.StartAsync(_test);
        using var sensor = await StartSensorAsync(new MemoryLog(failure: SourceState.PermissionDenied));
        using var channel = IpcChannel.Create(_test.Endpoint);
        var client = new Management.ManagementClient(channel);

        await WaitForAsync(async () =>
            (await client.GetStatusAsync(new GetStatusRequest(), cancellationToken: Token)).Sensor.Sources
                .Contains(new SourceStatus { Name = "memory/log", State = SourceState.PermissionDenied }));
    }

    private async Task<IHost> StartSensorAsync(ILogSource log)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Services.AddSensor(() => IpcChannel.Create(_test.Endpoint));
        builder.Services.AddSingleton(log);
        var host = builder.Build();
        await host.StartAsync(Token);
        return host;
    }

    private async Task<string> SavedPositionAsync()
    {
        using var channel = IpcChannel.Create(_test.Endpoint);
        return (await new SensorGateway.SensorGatewayClient(channel).GetPositionAsync(
            new GetPositionRequest { Source = "memory/log" }, cancellationToken: Token)).Position;
    }

    private static Task WaitForAsync(Func<bool> condition) => WaitForAsync(() => Task.FromResult(condition()));

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }

    private sealed class MemoryLog(string user = "root", SourceState? failure = null) : ILogSource
    {
        private readonly DateTimeOffset _start = DateTimeOffset.UtcNow;
        private volatile int _count;

        public string Name => "memory/log";

        public bool IsRead { get; private set; }

        public void Write(int count) => _count += count;

        public async IAsyncEnumerable<LogBatch> ReadAsync(
            string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (failure is { } state)
            {
                throw new LogSourceException(state, "Test");
            }

            var next = position is null ? _count : int.Parse(position, null);
            yield return new LogBatch([], $"{next}");
            IsRead = true;

            while (true)
            {
                var end = _count;

                if (end > next)
                {
                    yield return new LogBatch([.. Enumerable.Range(next, end - next).Select(CreateEvent)], $"{end}");
                    next = end;
                }

                await Task.Delay(20, cancellationToken);
            }
        }

        private CollectedEvent CreateEvent(int i) =>
            new("auth.failure", _start.AddMilliseconds(i), $"{i}", "203.0.113.7", user, user);
    }
}
