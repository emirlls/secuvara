using Secuvara.Contracts.Ipc;
using Secuvara.Server;
using Secuvara.Server.Storage;

await using var app = ServerHost.Create(IpcEndpoint.FromEnvironment(), DataDirectory.FromEnvironment(), args);
await app.RunAsync();
