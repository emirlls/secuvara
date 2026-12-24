using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;

namespace Secuvara.Cli.Commands;

/// <summary>What a machine that joined a server can say about itself.</summary>
internal static class JoinedStatus
{
    // Asks for the position of a source that does not exist, which changes nothing on the server.
    private const string NoSource = "status/check";

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    public static async Task<int> WriteAsync(
        LocalMachine machine, TextWriter output, bool asJson, CancellationToken cancellationToken)
    {
        var connection = Load(machine.ConnectionFile);
        var isAccepted = await IsAcceptedAsync(connection, cancellationToken);
        var isRunning = machine.Services.IsRunning(ServiceNames.Sensor);
        var server = connection.Server.ToString();

        await output.WriteLineAsync(asJson
            ? StatusReport.ToJson(server, isAccepted, isRunning)
            : Layout.Table([
                [Text.Server, isAccepted ? Text.ReportsTo(server) : Text.NotAccepted(server)],
                [Text.Sensor, isRunning ? Text.ServiceRunning : Text.ServiceStopped],
            ]));

        return isAccepted && isRunning ? ExitCode.Success : ExitCode.ServiceUnavailable;
    }

    private static ServerConnection Load(string path)
    {
        try
        {
            return ServerConnection.Load(path) ?? throw new RefusedException(ExitCode.NotFound, Text.NotJoined);
        }
        catch (InvalidDataException exception)
        {
            throw new RefusedException(ExitCode.InvalidValue, exception.Message);
        }
    }

    private static async Task<bool> IsAcceptedAsync(ServerConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            using var channel = RemoteChannel.Create(connection);
            await new SensorGateway.SensorGatewayClient(channel).GetPositionAsync(
                new GetPositionRequest { Source = NoSource },
                deadline: DateTime.UtcNow + s_timeout,
                cancellationToken: cancellationToken);
            return true;
        }
        catch (RpcException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
