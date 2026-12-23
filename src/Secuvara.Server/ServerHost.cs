using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc;
using Secuvara.Server.Ipc;

namespace Secuvara.Server;

/// <summary>Composition root of the server.</summary>
internal static class ServerHost
{
    public static WebApplication Create(IpcEndpoint endpoint, string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Host.UseWindowsService(options => options.ServiceName = "SecuvaraServer");
        builder.Host.UseSystemd();

        // Every heartbeat is a request; logging each one would bury what matters.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SensorMonitor>();
        builder.Services.AddSingleton<ServerInfo>();
        builder.AddIpc(endpoint);

        var app = builder.Build();
        app.MapIpc();
        return app;
    }
}
