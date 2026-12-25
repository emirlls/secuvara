using Secuvara.Cli.Services;
using Secuvara.Contracts;

namespace Secuvara.IntegrationTests.Backups;

/// <summary>Plays the service manager with a server that really starts and stops.</summary>
internal sealed class InstalledServer(TestEndpoint test) : IServiceControl, IAsyncDisposable
{
    private RunningServer? _server;

    public List<string> Changes { get; } = [];

    public RunningServer Server => _server ?? throw new InvalidOperationException("The server is stopped.");

    public bool IsSensorRunning { get; set; }

    public bool IsRunning(string service) => service == ServiceNames.Server ? _server is not null : IsSensorRunning;

    public void Start(string service)
    {
        Changes.Add($"start {service}");

        if (service == ServiceNames.Server)
        {
            _server ??= RunningServer.StartAsync(test).GetAwaiter().GetResult();
        }
    }

    public void Stop(string service)
    {
        Changes.Add($"stop {service}");

        if (service == ServiceNames.Server)
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    public void AllowConnection(string service, string host) => Changes.Add($"allow {service} {host}");

    public void DenyConnections(string service) => Changes.Add($"deny {service}");

    public void AllowBlocking(string service) => Changes.Add($"allow blocking {service}");

    public void DenyBlocking(string service) => Changes.Add($"deny blocking {service}");

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
            _server = null;
        }
    }
}
