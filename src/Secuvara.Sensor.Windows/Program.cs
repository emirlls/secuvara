using System.Diagnostics;
using System.Runtime.Versioning;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Startup;
using Secuvara.Sensor;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;
using Secuvara.Sensor.Windows;

[assembly: SupportedOSPlatform("windows")]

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

var webFolders = options.WebFolders ?? WindowsWebFolders.Find();

// Windows keeps every scheduled task as a file. Its log about them is turned off, but the files are
// always there. Its own tasks change with every update.
var tasks = Path.Combine(Environment.SystemDirectory, "Tasks");
var ownTasks = Path.Combine(tasks, "Microsoft") + Path.DirectorySeparatorChar;

builder.Services.AddWindowsService(options => options.ServiceName = ServiceNames.WindowsSensor);
builder.Services.AddSensor(createChannel);
builder.Services.AddBlocking<WindowsAddressFirewall>();
builder.Services.AddSingleton<ILogSource>(services => new EventLogSource(
    "eventlog/Security",
    "Security",
    EventLogSource.SecurityQuery,
    xml => WindowsSecurityEventParser.Parse(xml, WindowsAccounts.FindName, RemoteDesktopLog.FindAddress),
    services.GetRequiredService<ILogger<EventLogSource>>()));
builder.Services.AddSingleton<ILogSource>(services => new EventLogSource(
    "eventlog/System",
    "System",
    EventLogSource.ServiceQuery,
    xml => WindowsServiceEventParser.Parse(xml, WindowsAccounts.FindPerson, AppContext.BaseDirectory),
    services.GetRequiredService<ILogger<EventLogSource>>()));
builder.Services.AddSingleton<ILogSource>(services => new EventLogSource(
    "eventlog/defender",
    "Microsoft-Windows-Windows Defender/Operational",
    EventLogSource.DefenderQuery,
    WindowsDefenderEventParser.Parse,
    services.GetRequiredService<ILogger<EventLogSource>>()));
builder.Services.AddSwitched(
    services => new EventLogSource(
        "processes/webserver",
        "Security",
        EventLogSource.ProcessQuery,
        WindowsProcessEventParser.Parse,
        services.GetRequiredService<ILogger<EventLogSource>>()),
    () => webFolders.Any(Directory.Exists) ? AuditPolicy.FindProcessCreation() : SourceState.NotConfigured);
builder.Services.AddSwitched(
    services => new EventLogSource(
        "processes/commands",
        "Security",
        EventLogSource.ProcessQuery,
        WindowsCommandEventParser.Parse,
        services.GetRequiredService<ILogger<EventLogSource>>()),
    AuditPolicy.FindProcessCreation);
builder.Services.AddSingleton<ILogSource>(services => new EventLogSource(
    "eventlog/powershell",
    "Microsoft-Windows-PowerShell/Operational",
    EventLogSource.PowerShellQuery,
    WindowsPowerShellEventParser.Parse,
    services.GetRequiredService<ILogger<EventLogSource>>()));
builder.Services.AddSwitched(
    services => new EventLogSource(
        "eventlog/sysmon",
        WindowsSysmon.Log,
        EventLogSource.SysmonQuery,
        new WindowsSysmonEventParser(services.GetRequiredService<TimeProvider>()).Parse,
        services.GetRequiredService<ILogger<EventLogSource>>()),
    WindowsSysmon.FindState);
builder.Services.AddWindowsFirewallLog(WindowsFirewall.LogPaths, WindowsFirewall.FindState);
builder.Services.AddFiles<WindowsFileFacts>("files/autostart", new FileWatch(
    CollectedEventTypes.TaskAdded, [tasks], path => !path.StartsWith(ownTasks, StringComparison.OrdinalIgnoreCase), AutostartText.OfWindowsTask));
builder.Services.AddFiles<WindowsFileFacts>("files/web", FileWatch.Scripts(webFolders));
builder.Services.AddFiles<WindowsFileFacts>("files/startup", new FileWatch(
    CollectedEventTypes.AutorunAdded, WindowsStartup.Folders(), _ => true, Describe: null));
builder.Services.AddAutorun("autorun/registry", WindowsRegistryAutorun.Read);
builder.Services.AddAutorun("autorun/wmi", WindowsWmiAutorun.Read);
builder.Services.AddProtection("protection/defender", WindowsDefender.FindProtection);
builder.Services.AddNetwork<IpHelperNeighborTable>();
builder.Services.AddIisLogs("web/iis", options.WebLogs.Iis ?? WebLogOptions.DefaultIis);

using var host = builder.Build();
host.FailAfterCrash();
await host.RunAsync();
return 0;
