using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Ipc;

internal sealed class SensorGatewayService(SensorMonitor monitor) : SensorGateway.SensorGatewayBase
{
    public override Task<HeartbeatReply> SendHeartbeat(HeartbeatRequest request, ServerCallContext context)
    {
        if (!SoftwareVersion.TryParse(request.SensorVersion, out var version))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "The sensor version is not valid."));
        }

        monitor.RecordHeartbeat(version);

        return Task.FromResult(new HeartbeatReply
        {
            NextHeartbeatIn = SensorHealth.HeartbeatInterval.ToDuration(),
        });
    }
}
