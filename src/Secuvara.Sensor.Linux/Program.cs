using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Ipc;
using Secuvara.Sensor;

[assembly: SupportedOSPlatform("linux")]

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddSystemd();
builder.Services.AddSensor(IpcEndpoint.FromEnvironment());

await builder.Build().RunAsync();
