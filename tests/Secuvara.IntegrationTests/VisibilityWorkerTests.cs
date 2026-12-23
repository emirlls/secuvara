using Secuvara.Application.Incidents;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

public sealed class VisibilityWorkerTests : IDisposable
{
    private readonly TestEndpoint _test = new();

    public void Dispose() => _test.Dispose();

    [Fact]
    public async Task An_unreadable_source_becomes_an_incident()
    {
        var token = TestContext.Current.CancellationToken;
        await using var server = await RunningServer.StartAsync(_test);
        using var channel = IpcChannel.Create(_test.Endpoint);

        await new SensorGateway.SensorGatewayClient(channel).SendHeartbeatAsync(
            new HeartbeatRequest
            {
                SensorVersion = "1.0.0",
                Sources = { new SourceStatus { Name = "journal/sshd", State = SourceState.PermissionDenied } },
            },
            cancellationToken: token);

        var incidents = server.GetService<IIncidentReader>();
        IReadOnlyList<IncidentSummary> found;
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while ((found = await incidents.ListAsync(10, token)).Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(200, token);
        }

        Assert.Equal(["SELF-001"], Assert.Single(found).RuleIds);
    }
}
