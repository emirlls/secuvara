using Google.Protobuf.WellKnownTypes;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests.Panel;

public abstract class PanelTestBase : IAsyncLifetime
{
    internal TestEndpoint Endpoint { get; } = new();

    internal RunningServer Server { get; private set; } = null!;

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => Server = await RunningServer.StartAsync(Endpoint);

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        Endpoint.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Reports failed logins, ten of which are enough for an incident.</summary>
    protected async Task ReportFailuresAsync(int first, int count, string ip = "203.0.113.7", string excerpt = "text")
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        var start = DateTime.UtcNow.Date;
        var request = new SendEventsRequest { Source = "journal/sshd", Host = "server-1", Position = $"{first + count}" };
        request.Events.AddRange(Enumerable.Range(first, count).Select(i => new Event
        {
            Type = "auth.failure",
            OccurredAt = start.AddSeconds(i).ToTimestamp(),
            SourceRef = $"{ip}-{i}",
            SourceIp = ip,
            User = "root",
            Excerpt = excerpt,
        }));
        await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(request, cancellationToken: Token);
    }
}
