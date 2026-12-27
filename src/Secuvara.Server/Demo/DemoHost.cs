using System.Net;
using Microsoft.AspNetCore.Authentication.Cookies;
using Secuvara.Application.Mail;
using Secuvara.Application.Reports;
using Secuvara.Application.Threats;
using Secuvara.Application.Updates;
using Secuvara.Application.Webhooks;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Startup;
using Secuvara.Server.Devices;

namespace Secuvara.Server.Demo;

/// <summary>
/// The server with invented data. It shares nothing with an installed one: neither the database,
/// nor the startup file, the port, the pipe or socket, or the cookie.
/// </summary>
internal static class DemoHost
{
    /// <param name="directory">An empty directory that belongs to the demo alone.</param>
    /// <param name="port">Where the panel listens, on this machine only.</param>
    /// <param name="password">The password of all sample accounts.</param>
    public static WebApplication Create(string directory, int port, string password) => ServerHost.Create(
        CreateEndpoint(directory),
        Path.Combine(directory, "data"),
        new StartupOptions(
            new PanelOptions { Address = IPAddress.Loopback.ToString(), Port = port },
            new SensorListenerOptions(),
            new DeviceListenerOptions()),
        args: [],
        services => Adapt(services, password));

    private static void Adapt(IServiceCollection services, string password)
    {
        // Somebody watches the terminal, who should find the password there. When the start fails,
        // the program itself says why.
        services.AddLogging(logging => logging
            .SetMinimumLevel(LogLevel.Warning)
            .AddFilter("Microsoft", LogLevel.Error)
            .AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Error)
            .AddFilter("Microsoft.AspNetCore", LogLevel.Error)
            .AddFilter("Microsoft.Extensions.Hosting", LogLevel.None));

        services.AddSingleton(new Edition(IsDemo: true));
        services.AddSingleton<IMailTransport, DemoMailTransport>();
        services.AddSingleton<IWebhookTransport, DemoWebhookTransport>();
        services.AddSingleton<IThreatListSource, DemoThreatListSource>();
        services.AddSingleton<IReleaseSource, DemoReleaseSource>();
        services.AddSingleton(DemoDevices.CreateDirectory());
        services.AddSingleton(new DemoAccounts(password));
        services.AddSingleton<DemoData>();
        services.AddHostedService<DemoWorker>();

        // Browsers send a cookie to every port of a machine, so one name would end the other session.
        services.Configure<CookieAuthenticationOptions>(
            CookieAuthenticationDefaults.AuthenticationScheme, options => options.Cookie.Name = "secuvara-demo");
    }

    private static IpcEndpoint CreateEndpoint(string directory) => new(
        OperatingSystem.IsWindows()
            ? $"secuvara-demo-{Guid.NewGuid():N}"
            : Path.Combine(directory, "ipc", "server.sock"));
}
