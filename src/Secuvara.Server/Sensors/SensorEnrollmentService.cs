using Google.Protobuf;
using Grpc.Core;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Sensors;

/// <summary>Lets a sensor join with a code. Its certificate is what it is known by afterwards.</summary>
internal sealed partial class SensorEnrollmentService(
    SensorAdministration sensors, ILogger<SensorEnrollmentService> logger) : SensorEnrollment.SensorEnrollmentBase
{
    public override async Task<JoinReply> Join(JoinRequest request, ServerCallContext context)
    {
        var fingerprint = SensorCaller.FingerprintOf(context.GetHttpContext());

        if (request.Secret.Length == SensorInvitations.SecretBytes
            && await sensors.JoinAsync(
                request.Secret.ToByteArray(), fingerprint, context.CancellationToken) is { } sensor)
        {
            LogJoined(sensor.Name, context.Peer);
            return new JoinReply { Name = sensor.Name };
        }

        LogRefused(context.Peer);
        throw new RpcException(new Status(StatusCode.PermissionDenied, "The code is not valid."));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The sensor {Name} joined from {Peer}.")]
    private partial void LogJoined(string name, string peer);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Peer} tried to join with a code that is not valid.")]
    private partial void LogRefused(string peer);
}
