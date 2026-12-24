using System.Net;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelNetworkTests : PanelTestBase
{
    private const string Gateway = "192.168.1.1";
    private const string Router = "00:00:5e:00:01:01";

    [Fact]
    public async Task An_analyst_approves_and_withdraws_a_gateway()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "analyst", UserRole.Analyst);
        await ReportGatewayAsync();
        Assert.Equal("awaitingApproval", await StateAsync(analyst));

        await analyst.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Put, "/api/network/approvals", Approval(Router));
        Assert.Equal("approved", await StateAsync(analyst));

        await analyst.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/network/approvals/0/{Gateway}/{Router}");
        Assert.Equal("awaitingApproval", await StateAsync(analyst));
    }

    [Fact]
    public async Task A_viewer_sees_the_network_but_cannot_approve()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        await ReportGatewayAsync();

        await viewer.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/network/approvals", Approval(Router));
        Assert.Equal("awaitingApproval", await StateAsync(viewer));
    }

    [Fact]
    public async Task Refuses_approvals_that_make_no_sense()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportGatewayAsync();

        await administrator.ExpectAsync(
            HttpStatusCode.BadRequest, HttpMethod.Put, "/api/network/approvals", Approval("nonsense"));
        await administrator.ExpectAsync(
            HttpStatusCode.NotFound,
            HttpMethod.Put,
            "/api/network/approvals",
            new { sensorId = 0, address = "192.168.1.77", mac = Router });
        await administrator.ExpectAsync(
            HttpStatusCode.NotFound, HttpMethod.Delete, $"/api/network/approvals/0/{Gateway}/{Router}");
    }

    private static object Approval(string mac) => new { sensorId = 0, address = Gateway, mac };

    private static async Task<string?> StateAsync(PanelClient client) =>
        (await client.GetAsync("/api/network")).GetProperty("devices").EnumerateArray()
            .Single(device => device.GetProperty("address").GetString() == Gateway)
            .GetProperty("state").GetString();

    private async Task ReportGatewayAsync()
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        await new SensorGateway.SensorGatewayClient(channel).ReportNetworkAsync(
            new ReportNetworkRequest
            {
                Host = "server-1",
                Neighbors = { new Neighbor { Interface = "eth0", Address = Gateway, Mac = Router, IsGateway = true } },
            },
            cancellationToken: Token);
    }
}
