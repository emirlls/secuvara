using System.Diagnostics;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Ipc;

internal sealed class ManagementService(SensorMonitor monitor, ServerInfo server) : Management.ManagementBase
{
    public override Task<GetStatusReply> GetStatus(GetStatusRequest request, ServerCallContext context) =>
        Task.FromResult(new GetStatusReply
        {
            Server = new ServerStatus
            {
                Version = server.Version,
                StartedAt = server.StartedAtUtc.ToTimestamp(),
            },
            Sensor = ToMessage(monitor.GetStatus()),
        });

    private static Contracts.Ipc.V1.SensorStatus ToMessage(Application.Sensors.SensorStatus status)
    {
        var message = new Contracts.Ipc.V1.SensorStatus
        {
            Connection = status.State switch
            {
                SensorState.NeverConnected => SensorConnection.NeverConnected,
                SensorState.Connected => SensorConnection.Connected,
                SensorState.Lost => SensorConnection.Lost,
                _ => throw new UnreachableException(),
            },
            LastSeenAt = status.LastSeenAtUtc?.ToTimestamp(),
        };

        if (status.Version is not null)
        {
            message.Version = status.Version.ToString();
        }

        return message;
    }
}
