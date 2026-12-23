namespace Secuvara.Server.Ipc;

/// <summary>
/// Marks connections that came over the pipe or socket, and the endpoints that only they may use.
/// The operating system has checked who opened such a connection, so these endpoints check nothing
/// more. Reached over the network, they would give everybody full control.
/// </summary>
internal sealed class IpcConnection
{
    private IpcConnection()
    {
    }

    public static IpcConnection Only { get; } = new();

    public static bool IsUsedBy(HttpContext context) => context.Features.Get<IpcConnection>() is not null;

    /// <summary>Hides local endpoints from the network, and the web panel from local connections.</summary>
    public static async Task SeparateAsync(HttpContext context, RequestDelegate next)
    {
        var isLocalEndpoint = context.GetEndpoint()?.Metadata.GetMetadata<IpcConnection>() is not null;

        if (isLocalEndpoint != IsUsedBy(context))
        {
            context.SetEndpoint(null);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
    }
}
