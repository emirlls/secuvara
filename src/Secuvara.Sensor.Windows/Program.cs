using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc;
using Secuvara.Sensor;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;
using Secuvara.Sensor.Windows;

[assembly: SupportedOSPlatform("windows")]

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddWindowsService(options => options.ServiceName = "SecuvaraSensor");
builder.Services.AddSensor(IpcEndpoint.FromEnvironment());
builder.Services.AddSingleton<ILogSource>(services => new EventLogSource(
    "Security",
    EventLogSource.SecurityQuery,
    WindowsSecurityEventParser.Parse,
    services.GetRequiredService<ILogger<EventLogSource>>()));

await builder.Build().RunAsync();
