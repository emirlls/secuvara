using Secuvara.Application.Backups;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Network;
using Secuvara.Application.Reports;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Application.Trends;
using Secuvara.Application.Users;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Startup;
using Secuvara.Infrastructure;
using Secuvara.Server.Ipc;
using Secuvara.Server.Panel;
using Secuvara.Server.Sensors;
using Secuvara.Server.Storage;
using Secuvara.Server.Workers;

namespace Secuvara.Server;

/// <summary>Composition root of the server.</summary>
internal static class ServerHost
{
    public static WebApplication Create(
        IpcEndpoint endpoint, string dataDirectory, StartupOptions options, string[] args)
    {
        PrivateDirectory.Prepare(dataDirectory);

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Host.UseWindowsService(options => options.ServiceName = ServiceNames.WindowsServer);
        builder.Host.UseSystemd();

        // Every heartbeat is a request; logging each one would bury what matters.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SensorMonitor>();
        builder.Services.AddSingleton(new ServerInfo(TimeProvider.System));
        builder.Services.AddSingleton<VisibilityCheck>();
        builder.Services.AddSingleton<EventIngestion>();
        builder.Services.AddSingleton<NetworkMonitor>();
        builder.Services.AddInfrastructure(dataDirectory);
        builder.Services.AddHostedService<DatabaseStartup>();
        builder.Services.AddHostedService<VisibilityWorker>();
        builder.Services.AddHostedService<RetentionWorker>();
        builder.Services.AddHostedService<StorageWorker>();
        builder.Services.AddHostedService<MailWorker>();
        builder.Services.AddSingleton<Retention>();
        builder.Services.AddSingleton<StorageLimit>();
        builder.Services.AddSingleton<BackupCreation>();
        builder.Services.AddSingleton<SecurityReports>();
        builder.Services.AddSingleton<TrendReports>();
        builder.Services.AddSingleton<MailWriter>();
        builder.Services.AddSingleton<Notifications>();
        builder.Services.AddSingleton<MailAdministration>();
        builder.Services.AddSingleton<MailDelivery>();
        builder.Services.AddSingleton<RecipientAdministration>();
        builder.Services.AddSingleton<SettingsAdministration>();
        builder.Services.AddSingleton<RuleAdministration>();
        builder.Services.AddSingleton<IncidentHandling>();
        builder.Services.AddSingleton<Pentests>();
        builder.Services.AddSingleton<PentestReport>();
        builder.Services.AddSingleton<SelfTests>();
        builder.Services.AddSingleton<SetupCodes>();
        builder.Services.AddScoped<SignIn>();
        builder.Services.AddScoped<OwnAccount>();
        builder.Services.AddScoped<UserAdministration>();
        builder.AddIpc(endpoint);
        builder.AddPanel(options.Panel, dataDirectory);
        builder.Services.AddSingleton(options.Sensors);
        builder.AddSensorListener(options.Sensors, dataDirectory);

        var app = builder.Build();
        app.UseRouting();
        app.Use(Entrance.SeparateAsync);
        app.UsePanel();
        app.MapIpc();
        app.MapPanel();
        return app;
    }
}
