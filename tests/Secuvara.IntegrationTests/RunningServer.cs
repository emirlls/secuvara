using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Server;
using Secuvara.Server.Panel;

namespace Secuvara.IntegrationTests;

internal sealed class RunningServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private RunningServer(WebApplication app) => _app = app;

    public static async Task<RunningServer> StartAsync(TestEndpoint test, PanelOptions? panel = null)
    {
        var app = ServerHost.Create(
            test.Endpoint, test.DataDirectory, panel ?? new PanelOptions { Port = 0 }, []);

        try
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            SqliteConnection.ClearAllPools();
            throw;
        }

        return new RunningServer(app);
    }

    /// <summary>The address of the web panel, on a port chosen by the system.</summary>
    public Uri PanelAddress => new(_app.Urls.Single(url => url.Contains("127.0.0.1", StringComparison.Ordinal)));

    public IServiceProvider Services => _app.Services;

    public T GetService<T>() where T : notnull => _app.Services.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }
}
