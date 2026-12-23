using System.Runtime.Versioning;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Secuvara.Contracts.Ipc;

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
        app.MapGrpcService<SensorGatewayService>().WithMetadata(IpcConnection.Only).AllowAnonymous();
        app.MapGrpcService<ManagementService>().WithMetadata(IpcConnection.Only).AllowAnonymous();
    }

    private static void Configure(ListenOptions listen)
    {
        listen.Protocols = HttpProtocols.Http2;
        listen.Use(next => connection =>
        {
            connection.Features.Set(IpcConnection.Only);
            return next(connection);
        });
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
