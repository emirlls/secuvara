using System.Net;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Contracts.Remote;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelSensorTests : IAsyncLifetime
{
    private readonly TestEndpoint _test = new();
    private RunningServer _server = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _server = await RunningServer.StartAsync(_test, sensors: RemoteMachine.Listener);

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _test.Dispose();
    }

    [Fact]
    public async Task An_administrator_lets_a_machine_join_and_revokes_it()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(_server);
        using var response = await administrator.SendAsync(
            HttpMethod.Post, "/api/sensors/join-codes", new { name = "web-1" });
        var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token)).RootElement;
        Assert.True(JoinCode.TryParse(created.GetProperty("code").GetString()!, out var code));
        using var machine = RemoteMachine.CreateStranger(_server);
        await machine.JoinAsync(code);

        var joined = (await GetMachinesAsync(administrator)).Single(m => !m.GetProperty("isLocal").GetBoolean());
        Assert.Equal("web-1", joined.GetProperty("name").GetString());
        Assert.Equal("neverConnected", joined.GetProperty("sensor").GetString());

        var path = $"/api/sensors/{joined.GetProperty("id").GetInt64()}";
        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, path);
        await administrator.ExpectAsync(HttpStatusCode.NotFound, HttpMethod.Delete, path);
        Assert.Single(await GetMachinesAsync(administrator));

        var audit = (await _server.GetService<IAuditLog>().ListAsync(null, 2, Token)).ToList();
        Assert.Equal([AuditActions.SensorRevoked, AuditActions.SensorJoined], audit.Select(entry => entry.Action));
        Assert.All(audit, entry => Assert.Equal(("admin", "web-1"), (entry.Actor, entry.Target)));
    }

    [Fact]
    public async Task Says_what_is_wrong_with_a_name()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(_server);
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");

        await administrator.ExpectAsync(
            HttpStatusCode.Conflict, HttpMethod.Post, "/api/sensors/join-codes", new { name = "web-1" });
        await administrator.ExpectAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, "/api/sensors/join-codes", new { name = "<b>" });
    }

    [Fact]
    public async Task An_analyst_sees_the_machines_but_cannot_change_them()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(_server);
        using var analyst = await administrator.CreateUserAsync(_server, "analyst", UserRole.Analyst);
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");

        Assert.Equal(2, (await GetMachinesAsync(analyst)).Count);
        await analyst.ExpectAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, "/api/sensors/join-codes", new { name = "web-2" });
        await analyst.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Delete, "/api/sensors/1");
    }

    private static async Task<List<JsonElement>> GetMachinesAsync(PanelClient client) =>
        [.. (await client.GetAsync("/api/coverage")).GetProperty("machines").EnumerateArray()];
}
