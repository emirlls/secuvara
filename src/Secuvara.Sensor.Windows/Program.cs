using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Sensor;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;
using Secuvara.Sensor.Windows;

[assembly: SupportedOSPlatform("windows")]

SensorOptions options;

try
{
    options = SensorOptions.Load();
}
catch (InvalidSensorOptionsException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);

    // Nobody sees the output of a Windows service.
    if (WindowsServiceHelpers.IsWindowsService())
    {
        EventLog.WriteEntry("secuvara-sensor", exception.Message, EventLogEntryType.Error);
    }

    return 1;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddWindowsService(options => options.ServiceName = ServiceNames.WindowsSensor);
builder.Services.AddSensor(IpcEndpoint.FromEnvironment());
builder.Services.AddSingleton<ILogSource>(services => new EventLogSource(
    "Security",
    EventLogSource.SecurityQuery,
    WindowsSecurityEventParser.Parse,
    services.GetRequiredService<ILogger<EventLogSource>>()));
builder.Services.AddNetwork<IpHelperNeighborTable>();
builder.Services.AddIisLogs("web/iis", options.WebLogs.Iis ?? WebLogOptions.DefaultIis);

await builder.Build().RunAsync();
return 0;
