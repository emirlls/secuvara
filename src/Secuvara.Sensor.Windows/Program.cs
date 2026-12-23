using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Ipc;
using Secuvara.Sensor;

[assembly: SupportedOSPlatform("windows")]

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddWindowsService(options => options.ServiceName = "SecuvaraSensor");
builder.Services.AddSensor(IpcEndpoint.FromEnvironment());

await builder.Build().RunAsync();
