using System.CommandLine;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;

namespace Secuvara.Cli;

/// <summary>Asks the server and turns failures into a message and an exit code.</summary>
internal static class ServerCall
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMilliseconds(500);

    /// <param name="endpoint">Where the server listens.</param>
    /// <param name="call">Asks the server. Must pass the options on.</param>
    /// <param name="result">The command line, which also says where to write.</param>
    /// <param name="format">Turns the reply into text, or throws a <see cref="RefusedException"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="notFound">The message for something that does not exist.</param>
    /// <param name="timeout">How long to wait, if five seconds are not enough.</param>
    public static Task<int> RunAsync<TReply>(
        IpcEndpoint endpoint,
        ParseResult result,
        Func<Management.ManagementClient, CallOptions, AsyncUnaryCall<TReply>> call,
        Func<TReply, string> format,
        CancellationToken cancellationToken,
        string? notFound = null,
        TimeSpan? timeout = null) =>
        RunAsync(
            endpoint,
            result,
            async (client, options) => await call(client, options),
            format,
            cancellationToken,
            notFound,
            timeout);

    /// <summary>Does the same for a command that asks more than once.</summary>
    public static async Task<int> RunAsync<TReply>(
        IpcEndpoint endpoint,
        ParseResult result,
        Func<Management.ManagementClient, CallOptions, Task<TReply>> call,
        Func<TReply, string> format,
        CancellationToken cancellationToken,
        string? notFound = null,
        TimeSpan? timeout = null)
    {
        try
        {
            var reply = await AskAsync(endpoint, call, cancellationToken, notFound, timeout);

            await result.InvocationConfiguration.Output.WriteLineAsync(format(reply));
            return ExitCode.Success;
        }
        catch (RefusedException exception)
        {
            await result.InvocationConfiguration.Error.WriteLineAsync(exception.Message);
            return exception.ExitCode;
        }
    }

    /// <summary>Returns the reply, for a command that does more than showing it.</summary>
    /// <exception cref="RefusedException">The server did not answer.</exception>
    public static async Task<TReply> AskAsync<TReply>(
        IpcEndpoint endpoint,
        Func<Management.ManagementClient, CallOptions, Task<TReply>> call,
        CancellationToken cancellationToken,
        string? notFound = null,
        TimeSpan? timeout = null)
    {
        try
        {
            using var channel = IpcChannel.Create(endpoint);
            var options = new CallOptions(
                deadline: DateTime.UtcNow + (timeout ?? s_timeout), cancellationToken: cancellationToken);

            return await call(new Management.ManagementClient(channel), options);
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            var exitCode = IpcFailure.ToExitCode(exception);

            throw new RefusedException(exitCode, exitCode switch
            {
                ExitCode.NotFound when notFound is not null => notFound,
                ExitCode.PermissionDenied => Text.PermissionDenied,
                ExitCode.ServiceUnavailable when File.Exists(ServerConnection.FindPath()) => Text.JoinedElsewhere,
                ExitCode.ServiceUnavailable => Text.ServerUnreachable,
                _ => Text.ServerError,
            });
        }
    }

    /// <summary>Waits until a server that was just started answers.</summary>
    /// <exception cref="RefusedException">It did not answer in time.</exception>
    public static async Task WaitAsync(IpcEndpoint endpoint, TimeSpan patience, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(patience);

        while (true)
        {
            try
            {
                using var channel = IpcChannel.Create(endpoint);
                await new Management.ManagementClient(channel).GetStatusAsync(
                    new GetStatusRequest(), cancellationToken: timeout.Token);
                return;
            }
            catch (RpcException) when (!timeout.IsCancellationRequested)
            {
                await Task.Delay(s_pollInterval, timeout.Token);
            }
            catch (Exception exception) when (
                exception is RpcException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new RefusedException(ExitCode.ServiceUnavailable, Text.ServerUnreachable);
            }
        }
    }
}

/// <summary>The server understood the request but did not accept a value.</summary>
internal sealed class RefusedException(int exitCode, string message) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
