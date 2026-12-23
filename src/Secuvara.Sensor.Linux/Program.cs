using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Ipc;
using Secuvara.Sensor;
using Secuvara.Sensor.Linux;
using Secuvara.Sensor.Sources;

[assembly: SupportedOSPlatform("linux")]

SensorOptions options;

try
{
    options = SensorOptions.Load();
}
catch (InvalidSensorOptionsException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);
    return 1;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddSystemd();
builder.Services.AddSensor(IpcEndpoint.FromEnvironment());
builder.Services.AddSingleton<ILogSource, JournalSource>();
builder.Services.AddNetwork<ProcNeighborTable>();
builder.Services.AddCombinedLogs("web/nginx", options.WebLogs.Nginx ?? WebLogOptions.DefaultNginx);
builder.Services.AddCombinedLogs("web/apache", options.WebLogs.Apache ?? WebLogOptions.DefaultApache);

await builder.Build().RunAsync();
return 0;
