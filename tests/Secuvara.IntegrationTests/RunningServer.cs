using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Contracts.Startup;
using Secuvara.Server;
using Secuvara.Server.Panel;
using Secuvara.Server.Sensors;

namespace Secuvara.IntegrationTests;

internal sealed class RunningServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    private RunningServer(WebApplication app) => _app = app;

    public static Task<RunningServer> StartAsync(
        TestEndpoint test, PanelOptions? panel = null, SensorListenerOptions? sensors = null, DeviceListenerOptions? devices = null) =>
        StartAsync(ServerHost.Create(
            test.Endpoint,
            test.DataDirectory,
            new StartupOptions(
                panel ?? new PanelOptions { Port = 0 },
                sensors ?? new SensorListenerOptions(),
                devices ?? new DeviceListenerOptions()),
            []));

    public static async Task<RunningServer> StartAsync(WebApplication app)
    {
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
    public Uri PanelAddress => new(NetworkUrls[0]);

    /// <summary>Where sensors on other machines connect. Null when the server does not listen for them.</summary>
    public Uri? SensorAddress => NetworkUrls is [_, var url] ? new Uri(url) : null;

    private List<string> NetworkUrls =>
        [.. _app.Urls.Where(url => url.Contains("127.0.0.1", StringComparison.Ordinal))];

    public IServiceProvider Services => _app.Services;

    public T GetService<T>() where T : notnull => _app.Services.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync(CancellationToken.None);
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }
}
