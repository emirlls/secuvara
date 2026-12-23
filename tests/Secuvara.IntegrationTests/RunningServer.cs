using Microsoft.AspNetCore.Builder;
using Secuvara.Contracts.Ipc;
using Secuvara.Server;

namespace Secuvara.IntegrationTests;

internal sealed class RunningServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private RunningServer(WebApplication app) => _app = app;

    public static async Task<RunningServer> StartAsync(IpcEndpoint endpoint)
    {
        var app = ServerHost.Create(endpoint, []);

        try
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return new RunningServer(app);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
    }
}
