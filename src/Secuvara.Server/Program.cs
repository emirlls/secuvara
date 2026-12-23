using Secuvara.Contracts.Ipc;
using Secuvara.Server;
using Secuvara.Server.Panel;
using Secuvara.Server.Storage;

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
    return 1;
}
