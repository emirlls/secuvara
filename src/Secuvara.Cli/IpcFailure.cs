using System.Net.Sockets;
using Grpc.Core;

namespace Secuvara.Cli;

internal static class IpcFailure
{
    public static int ToExitCode(RpcException exception) => exception.StatusCode switch
    {
        StatusCode.NotFound => ExitCode.NotFound,
        StatusCode.Unknown => ExitCode.ServerError,
        _ when IsAccessDenied(exception) => ExitCode.PermissionDenied,
        _ => ExitCode.ServiceUnavailable,
    };

    private static bool IsAccessDenied(RpcException exception)
    {
        for (var cause = exception.Status.DebugException; cause is not null; cause = cause.InnerException)
        {
            if (cause is UnauthorizedAccessException or SocketException { SocketErrorCode: SocketError.AccessDenied })
            {
                return true;
            }
        }

        return false;
    }
}
