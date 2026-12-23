using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli;

/// <summary>Asks the server and turns failures into a message and an exit code.</summary>
internal static class ServerCall
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    /// <param name="call">Asks the server. Must pass the options on.</param>
    /// <param name="format">Turns the reply into text.</param>
    /// <param name="notFound">The message for something that does not exist.</param>
    public static async Task<int> RunAsync<TReply>(
        IpcEndpoint endpoint,
        Func<Management.ManagementClient, CallOptions, AsyncUnaryCall<TReply>> call,
        Func<TReply, string> format,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken,
        string? notFound = null)
    {
        try
        {
            using var channel = IpcChannel.Create(endpoint);
            var options = new CallOptions(deadline: DateTime.UtcNow + s_timeout, cancellationToken: cancellationToken);
            var reply = await call(new Management.ManagementClient(channel), options);

            await output.WriteLineAsync(format(reply));
            return ExitCode.Success;
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            var exitCode = IpcFailure.ToExitCode(exception);

            await error.WriteLineAsync(exitCode switch
            {
                ExitCode.NotFound when notFound is not null => notFound,
                ExitCode.PermissionDenied => Text.PermissionDenied,
                ExitCode.ServiceUnavailable => Text.ServerUnreachable,
                _ => Text.ServerError,
            });
            return exitCode;
        }
    }
}
