using System.Diagnostics;
using Microsoft.Extensions.Hosting.WindowsServices;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;
using Secuvara.Server;
using Secuvara.Server.Demo;
using Secuvara.Server.Panel;

if (DemoOptions.IsWanted(args))
{
    return await DemoProgram.RunAsync(args);
}

if (JoinedMachine.IsThis(ServerConnection.FindPath()))
{
    using var idle = JoinedMachine.CreateIdleHost(args);
    await idle.RunAsync();
    return 0;
}

try
{
    await using var app = ServerHost.Create(
        IpcEndpoint.FromEnvironment(), DataDirectory.FromEnvironment(), StartupFile.Load(), args);
    app.FailAfterCrash();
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
