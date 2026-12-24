using Grpc.Net.Client;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;

namespace Secuvara.Sensor;

/// <summary>Finds the server that the sensor reports to: the one on this machine, or the one it joined.</summary>
public static class ServerChannel
{
    /// <exception cref="InvalidStartupFileException">The machine joined a server, but it is not clear which.</exception>
    public static Func<GrpcChannel> Find()
    {
        try
        {
            return ServerConnection.Load(ServerConnection.FindPath()) is { } connection
                ? () => RemoteChannel.Create(connection)
                : () => IpcChannel.Create(IpcEndpoint.FromEnvironment());
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            // Reporting to the wrong server would look as if everything was fine.
            throw new InvalidStartupFileException(exception.Message, exception);
        }
    }
}
