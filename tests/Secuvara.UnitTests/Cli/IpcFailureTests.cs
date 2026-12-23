using System.Net.Sockets;
using Grpc.Core;
using Secuvara.Cli;

namespace Secuvara.UnitTests.Cli;

public sealed class IpcFailureTests
{
    [Fact]
    public void A_denied_pipe_is_a_permission_problem() =>
        Assert.Equal(ExitCode.PermissionDenied, ExitCodeFor(new UnauthorizedAccessException()));

    [Fact]
    public void A_denied_socket_is_a_permission_problem() =>
        Assert.Equal(
            ExitCode.PermissionDenied,
            ExitCodeFor(new SocketException((int)SocketError.AccessDenied)));

    [Fact]
    public void A_missing_server_is_not_a_permission_problem() =>
        Assert.Equal(ExitCode.ServiceUnavailable, ExitCodeFor(new TimeoutException()));

    // The transport reports connection problems as the cause of an HTTP failure.
    private static int ExitCodeFor(Exception cause) =>
        IpcFailure.ToExitCode(new RpcException(new Status(
            StatusCode.Unavailable,
            "Connecting failed.",
            new HttpRequestException("Connecting failed.", cause))));
}
