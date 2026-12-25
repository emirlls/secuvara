using System.Reflection;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Blocking;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor;

/// <summary>Tells the server that the sensor is alive, and keeps trying while the server is away.</summary>
internal sealed partial class HeartbeatWorker(
    SensorGateway.SensorGatewayClient client,
    SourceStatusBoard sources,
    AddressBlocking blocking,
    TimeProvider timeProvider,
    ILogger<HeartbeatWorker> logger) : BackgroundService
{
    private static readonly TimeSpan s_callTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_retryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_minimumDelay = TimeSpan.FromSeconds(1);

    /// <summary>A server in the wrong hands must not be able to keep the sensor quiet for long.</summary>
    private static readonly TimeSpan s_maximumDelay = TimeSpan.FromMinutes(1);

    private static readonly string s_version =
        typeof(HeartbeatWorker).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    private bool? _isConnected;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await blocking.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await blocking.StartAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = await SendAsync(stoppingToken);
            await Task.Delay(delay, timeProvider, stoppingToken);
        }
    }

    private async Task<TimeSpan> SendAsync(CancellationToken stoppingToken)
    {
        try
        {
            var reply = await client.SendHeartbeatAsync(
                new HeartbeatRequest
                {
                    SensorVersion = s_version,
                    Sources = { sources.GetAll() },
                    SentAt = timeProvider.GetUtcNow().ToTimestamp(),
                    Blocking = blocking.State,
                    BlockedAddresses = { blocking.Addresses },
                },
                deadline: DateTime.UtcNow + s_callTimeout,
                cancellationToken: stoppingToken);

            ReportConnected();

            if (await blocking.UpdateAsync(reply.Blocks, stoppingToken))
            {
                // Whoever blocked an address waits for the answer.
                return s_minimumDelay;
            }

            var requested = reply.NextHeartbeatIn?.ToTimeSpan() ?? s_retryDelay;
            return TimeSpan.FromTicks(Math.Clamp(requested.Ticks, s_minimumDelay.Ticks, s_maximumDelay.Ticks));
        }
        catch (RpcException exception) when (!stoppingToken.IsCancellationRequested)
        {
            ReportDisconnected(exception);
            await blocking.ExpireAsync(stoppingToken);
            return s_retryDelay;
        }
    }

    // Only changes are logged; a server that is down for a day should not fill the log.
    private void ReportConnected()
    {
        if (_isConnected != true)
        {
            _isConnected = true;
            LogConnected();
        }
    }

    private void ReportDisconnected(RpcException exception)
    {
        if (_isConnected != false)
        {
            _isConnected = false;
            LogDisconnected(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Connected to the server.")]
    private partial void LogConnected();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server cannot be reached or does not accept this sensor. Retrying in the background.")]
    private partial void LogDisconnected(Exception exception);
}
