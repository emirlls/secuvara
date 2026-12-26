using System.Runtime.Versioning;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Startup;
using Secuvara.Sensor;
using Secuvara.Sensor.Linux;
using Secuvara.Sensor.Sources;

[assembly: SupportedOSPlatform("linux")]

SensorOptions options;
Func<GrpcChannel> createChannel;

try
{
    options = StartupFile.LoadSensor();
    createChannel = ServerChannel.Find();
}
catch (InvalidStartupFileException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);
    return 1;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

string[] webFolders = options.WebFolders ?? ["/var/www", "/srv/www", "/srv/http", "/usr/share/nginx/html"];

builder.Services.AddSystemd();
builder.Services.AddSensor(createChannel);
builder.Services.AddBlocking<NftablesFirewall>();
builder.Services.AddSwitched(_ => JournalSources.CreateLogins(), LinuxSwitches.Journal);
builder.Services.AddSwitched(_ => JournalSources.CreateAccounts(LinuxAccounts.FindName), LinuxSwitches.Journal);
builder.Services.AddAuthLog(LinuxSwitches.AuthLogs, LinuxSwitches.AuthLog);
builder.Services.AddSwitched(
    services => JournalSources.CreateFirewall(services.GetRequiredService<TimeProvider>()), LinuxSwitches.Firewall);
builder.Services.AddAuditLog(LinuxAccounts.FindName, () => LinuxSwitches.Audit(webFolders));
builder.Services.AddFiles<LinuxFileFacts>("files/autostart", LinuxAutostart.Watches);
builder.Services.AddFiles<LinuxFileFacts>("files/startup", LinuxAutorun.Watches());
builder.Services.AddLines<LinuxFileFacts>("files/ssh-keys", LinuxBackdoors.Keys);
builder.Services.AddLines<LinuxFileFacts>("files/shells", LinuxBackdoors.Startup);
builder.Services.AddFiles<LinuxFileFacts>("files/web", FileWatch.Scripts(webFolders));
builder.Services.AddNetwork<ProcNeighborTable>();
builder.Services.AddCombinedLogs("web/nginx", options.WebLogs.Nginx ?? WebLogOptions.DefaultNginx);
builder.Services.AddCombinedLogs("web/apache", options.WebLogs.Apache ?? WebLogOptions.DefaultApache);

using var host = builder.Build();
host.FailAfterCrash();
await host.RunAsync();
return 0;
