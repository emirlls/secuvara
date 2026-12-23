using Secuvara.Contracts.Ipc;
using Secuvara.Server;

await using var app = ServerHost.Create(IpcEndpoint.FromEnvironment(), args);
await app.RunAsync();
