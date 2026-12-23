using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Ipc;
using Secuvara.Sensor;
using Secuvara.Sensor.Linux;
using Secuvara.Sensor.Sources;

[assembly: SupportedOSPlatform("linux")]

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddSystemd();
builder.Services.AddSensor(IpcEndpoint.FromEnvironment());
builder.Services.AddSingleton<ILogSource, JournalSource>();

await builder.Build().RunAsync();
