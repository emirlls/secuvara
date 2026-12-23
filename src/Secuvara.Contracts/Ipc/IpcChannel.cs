using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.Principal;
using Grpc.Net.Client;

namespace Secuvara.Contracts.Ipc;

/// <summary>Creates gRPC channels that stay on this machine.</summary>
public static class IpcChannel
{
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(2);

    // Enough for a report about a very bad year.
    private const int MaxReceivedBytes = 64 * 1024 * 1024;

    // gRPC needs an address, but the connect callback decides where the bytes go.
    private const string PlaceholderAddress = "http://localhost";

    public static GrpcChannel Create(IpcEndpoint endpoint)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectCallback = async (_, cancellationToken) => OperatingSystem.IsWindows()
                ? await ConnectToPipeAsync(endpoint, cancellationToken)
                : await ConnectToSocketAsync(endpoint, cancellationToken),
        };

        return GrpcChannel.ForAddress(
            PlaceholderAddress,
            new GrpcChannelOptions
            {
                HttpHandler = handler,
                DisposeHttpClient = true,
                MaxReceiveMessageSize = MaxReceivedBytes,
            });
    }

    private static async Task<Stream> ConnectToPipeAsync(IpcEndpoint endpoint, CancellationToken cancellationToken)
    {
        // Anonymous keeps whoever owns the pipe from acting with the caller's identity.
        var pipe = new NamedPipeClientStream(
            ".",
            endpoint.Address,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.WriteThrough,
            TokenImpersonationLevel.Anonymous);

        try
        {
            await pipe.ConnectAsync(s_connectTimeout, cancellationToken);

            if (OperatingSystem.IsWindows() && !TrustedAccounts.IsOwnerOf(pipe))
            {
                throw new IOException($"The pipe '{endpoint.Address}' does not belong to the Secuvara server.");
            }

            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
    }

    private static async Task<Stream> ConnectToSocketAsync(IpcEndpoint endpoint, CancellationToken cancellationToken)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.Address), cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
