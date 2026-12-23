using Secuvara.Application.Detection;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc;
using Secuvara.Infrastructure;
using Secuvara.Server.Ipc;
using Secuvara.Server.Storage;
using Secuvara.Server.Workers;

namespace Secuvara.Server;

/// <summary>Composition root of the server.</summary>
internal static class ServerHost
{
    public static WebApplication Create(IpcEndpoint endpoint, string dataDirectory, string[] args)
    {
        PrivateDirectory.Prepare(dataDirectory);

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Host.UseWindowsService(options => options.ServiceName = "SecuvaraServer");
        builder.Host.UseSystemd();

        // Every heartbeat is a request; logging each one would bury what matters.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SensorMonitor>();
        builder.Services.AddSingleton(new ServerInfo(TimeProvider.System));
        builder.Services.AddSingleton<VisibilityCheck>();
        builder.Services.AddSingleton<EventIngestion>();
        builder.Services.AddInfrastructure(dataDirectory);
        builder.Services.AddHostedService<DatabaseMigration>();
        builder.Services.AddHostedService<VisibilityWorker>();
        builder.Services.AddHostedService<RetentionWorker>();
        builder.AddIpc(endpoint);

        var app = builder.Build();
        app.MapIpc();
        return app;
    }
}
