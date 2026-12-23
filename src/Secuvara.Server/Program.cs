using System.Diagnostics;
using Microsoft.Extensions.Hosting.WindowsServices;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Server;
using Secuvara.Server.Panel;

try
{
    await using var app = ServerHost.Create(
        IpcEndpoint.FromEnvironment(), DataDirectory.FromEnvironment(), StartupFile.Load(), args);
    await app.RunAsync();
    return 0;
}
catch (InvalidStartupFileException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);

    // Nobody sees the output of a Windows service.
    if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
    {
        EventLog.WriteEntry("secuvara-server", exception.Message, EventLogEntryType.Error);
    }

    return 1;
}
