using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Secuvara.Server;

/// <summary>
/// Where a connection came in, and which endpoints can be reached from there. The pipe or socket
/// gives full control, because the operating system has checked who opened it. Reached over the
/// network, the same endpoints would give it to everybody.
/// </summary>
internal sealed class Entrance
{
    private Entrance()
    {
    }

    /// <summary>The web panel, which is also what everything without a mark belongs to.</summary>
    public static Entrance Panel { get; } = new();

    /// <summary>The pipe or socket for programs on this machine.</summary>
    public static Entrance Local { get; } = new();

    /// <summary>Where sensors on other machines connect.</summary>
    public static Entrance Sensors { get; } = new();

    public static Entrance Of(HttpContext context) => context.Features.Get<Entrance>() ?? Panel;

    public void Mark(ListenOptions listen) => listen.Use(next => connection =>
    {
        connection.Features.Set(this);
        return next(connection);
    });

    /// <summary>Hides every endpoint that does not belong to the entrance.</summary>
    public static async Task SeparateAsync(HttpContext context, RequestDelegate next)
    {
        var allowed = context.GetEndpoint()?.Metadata.GetMetadata<ReachableFrom>()?.Entrances ?? [Panel];

        if (!allowed.Contains(Of(context)))
        {
            context.SetEndpoint(null);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next(context);
    }
}

/// <summary>Marks an endpoint that is not part of the web panel.</summary>
internal sealed class ReachableFrom(params Entrance[] entrances)
{
    public IReadOnlyList<Entrance> Entrances { get; } = entrances;
}
