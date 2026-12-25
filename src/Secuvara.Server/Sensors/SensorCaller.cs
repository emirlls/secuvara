using Grpc.Core;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Remote;
using Secuvara.Domain.Sensors;
using Secuvara.Server.Ipc;

namespace Secuvara.Server.Sensors;

/// <summary>Who sends something. Only the connection decides that, never the message.</summary>
/// <param name="SensorId">Identifies the sensor.</param>
/// <param name="Name">The name of its machine, or null for this one, which knows its own name.</param>
internal sealed record SensorCaller(long SensorId, string? Name)
{
    /// <summary>
    /// Looks the sensor up for every message, so that a revoked one is refused even on a connection
    /// that is already open.
    /// </summary>
    /// <exception cref="RpcException">Nobody knows the sensor.</exception>
    public static SensorCaller Of(ServerCallContext call, SensorDirectory directory)
    {
        var context = call.GetHttpContext();

        if (Entrance.Of(context) == Entrance.Local)
        {
            return new SensorCaller(JoinedSensor.LocalId, Name: null);
        }

        return directory.Find(FingerprintOf(context)) is { } sensor
            ? new SensorCaller(sensor.Id, sensor.Name)
            : throw Refused();
    }

    public static string FingerprintOf(HttpContext context) =>
        context.Connection.ClientCertificate is { } certificate
            ? PinnedCertificate.FingerprintOf(certificate)
            : throw Refused();

    public bool IsLocal => SensorId == JoinedSensor.LocalId;

    /// <summary>Returns the name for everything that the sensor reports.</summary>
    public string NameOr(string reported) => Name ?? SensorEventReader.Clean(reported);

    private static RpcException Refused() =>
        new(new Status(StatusCode.Unauthenticated, "This sensor is not known."));
}
