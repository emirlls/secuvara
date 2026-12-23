using System.Net.NetworkInformation;
using System.Net.Sockets;
using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Network;

/// <summary>Tells the server who answers in the network whenever that changes.</summary>
internal sealed partial class NetworkWorker(
    INeighborTable table,
    SensorGateway.SensorGatewayClient client,
    SourceStatusBoard board,
    TimeProvider timeProvider,
    ILogger<NetworkWorker> logger) : BackgroundService
{
    private const string Name = "net/arp";
    private const int MaxNeighbors = 5000;

    // Short, because an attacker and the real device overwrite each other's entry.
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(2);

    /// <summary>Even without a change, so that the server knows which devices are still there.</summary>
    private static readonly TimeSpan s_refreshInterval = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan s_callTimeout = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        HashSet<Neighbor> reported = [];
        long? reportedAt = null;
        board.Set(Name, SourceState.Starting);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var neighbors = Read();

                if (reportedAt is null
                    || !reported.SetEquals(neighbors)
                    || timeProvider.GetElapsedTime(reportedAt.Value) >= s_refreshInterval)
                {
                    await client.ReportNetworkAsync(
                        new ReportNetworkRequest { Host = Environment.MachineName, Neighbors = { neighbors } },
                        deadline: DateTime.UtcNow + s_callTimeout,
                        cancellationToken: stoppingToken);
                    reported = neighbors;
                    reportedAt = timeProvider.GetTimestamp();
                }

                board.Set(Name, SourceState.Working);
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (RpcException exception) when (exception.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded)
            {
                // The heartbeat already reports that the server is away.
            }
            catch (Exception exception)
            {
                if (board.Set(Name, SourceState.Failed))
                {
                    LogFailed(exception);
                }
            }

            await Task.Delay(s_interval, timeProvider, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private HashSet<Neighbor> Read()
    {
        var gateways = FindGateways();

        return
        [
            .. table.Read()
                .Select(neighbor => new Neighbor
                {
                    Interface = neighbor.Interface,
                    Address = neighbor.Address,
                    Mac = neighbor.Mac,
                    IsGateway = gateways.Contains((neighbor.Interface, neighbor.Address)),
                })
                // The ones that matter must not be the ones that are left out.
                .OrderByDescending(neighbor => neighbor.IsGateway)
                .Take(MaxNeighbors),
        ];
    }

    private static HashSet<(string Interface, string Address)> FindGateways() =>
    [
        .. from network in NetworkInterface.GetAllNetworkInterfaces()
           where network.OperationalStatus is OperationalStatus.Up or OperationalStatus.Unknown
           from gateway in network.GetIPProperties().GatewayAddresses
           where gateway.Address.AddressFamily == AddressFamily.InterNetwork
           select (network.Name, gateway.Address.ToString()),
    ];

    [LoggerMessage(Level = LogLevel.Error, Message = "The neighbors in the network cannot be read. Retrying in the background.")]
    private partial void LogFailed(Exception exception);
}
