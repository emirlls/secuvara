using System.Runtime.Versioning;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Secuvara.Contracts.Ipc;
using Secuvara.Server.Sensors;

namespace Secuvara.Server.Ipc;

internal static class IpcRegistration
{
    private const int MaxMessageBytes = 1024 * 1024;

    public static void AddIpc(this WebApplicationBuilder builder, IpcEndpoint endpoint)
    {
        builder.Services.AddGrpc(options => options.MaxReceiveMessageSize = MaxMessageBytes);

        if (OperatingSystem.IsWindows())
        {
            ListenOnPipe(builder.WebHost, endpoint);
        }
        else
        {
            ListenOnSocket(builder.WebHost, endpoint);
        }
    }

    public static void MapIpc(this WebApplication app)
    {
        app.MapGrpcService<SensorGatewayService>()
            .WithMetadata(new ReachableFrom(Entrance.Local, Entrance.Sensors))
            .RequireRateLimiting(SensorListener.RequestLimit)
            .AllowAnonymous();
        app.MapGrpcService<SensorEnrollmentService>()
            .WithMetadata(new ReachableFrom(Entrance.Sensors))
            .RequireRateLimiting(SensorListener.RequestLimit)
            .AllowAnonymous();
        app.MapGrpcService<ManagementService>()
            .WithMetadata(new ReachableFrom(Entrance.Local))
            .AllowAnonymous();
    }

    private static void Configure(ListenOptions listen)
    {
        listen.Protocols = HttpProtocols.Http2;
        Entrance.Local.Mark(listen);
    }

    [SupportedOSPlatform("windows")]
    private static void ListenOnPipe(ConfigureWebHostBuilder webHost, IpcEndpoint endpoint)
    {
        webHost.UseNamedPipes(options =>
        {
            options.CurrentUserOnly = false;
            options.PipeSecurity = PipeAccess.CreateSecurity();
        });
        webHost.ConfigureKestrel(options =>
            options.ListenNamedPipe(endpoint.Address, Configure));
    }

    [UnsupportedOSPlatform("windows")]
    private static void ListenOnSocket(ConfigureWebHostBuilder webHost, IpcEndpoint endpoint) =>
        webHost.ConfigureKestrel(options =>
        {
            SocketAccess.Prepare(endpoint.Address);
            options.ListenUnixSocket(endpoint.Address, Configure);
        });
}
