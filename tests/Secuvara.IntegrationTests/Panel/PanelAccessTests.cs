using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Secuvara.Application.Access;
using Secuvara.Server.Panel;

namespace Secuvara.IntegrationTests.Panel;

public sealed partial class PanelAccessTests : PanelTestBase
{
    private static readonly string[] s_publicEndpoints =
        ["GET /api/session", "POST /api/session", "POST /api/setup", "* /api/{*path:nonfile}"];

    private static readonly string[] s_ownAccountEndpoints =
    [
        "DELETE /api/session",
        "POST /api/account/mfa",
        "PUT /api/account/mfa",
        "PUT /api/account/password",
        "PUT /api/account/preferences",
    ];

    [Fact]
    public void Only_known_endpoints_work_without_a_permission()
    {
        var withoutPermission = Endpoints().Where(e => e.Permission is null).Select(e => $"{e.Method} {e.Path}").Order();

        Assert.Equal(s_publicEndpoints.Concat(s_ownAccountEndpoints).Order(), withoutPermission);
    }

    [Fact]
    public async Task Every_endpoint_refuses_roles_without_its_permission_and_allows_the_others()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "analyst", UserRole.Analyst);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        using var stranger = new PanelClient(Server);
        var protectedEndpoints = Endpoints().Where(e => e.Permission is not null).ToList();
        Assert.True(protectedEndpoints.Count >= 15);

        foreach (var (method, path, permission) in protectedEndpoints)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(stranger, method, path));

            foreach (var (client, role) in new[]
            {
                (viewer, UserRole.Viewer), (analyst, UserRole.Analyst), (administrator, UserRole.Administrator),
            })
            {
                var isRefused = await StatusAsync(client, method, path)
                    is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;

                Assert.True(
                    isRefused != RolePermissions.Allows(role, permission!.Value),
                    $"{role}: {method} {path} was {(isRefused ? "refused" : "allowed")}.");
            }
        }
    }

    [Fact]
    public async Task An_administrator_can_do_nothing_before_the_second_factor_is_set_up()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var second = await administrator.CreateUserAsync(Server, "second", UserRole.Administrator);

        Assert.Equal("mfaSetupRequired", await second.GetStateAsync());

        foreach (var (method, path, _) in Endpoints().Where(e => e.Permission is not null))
        {
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(second, method, path));
        }

        await second.SetUpMfaAsync();
        await second.GetAsync("/api/users");
    }

    // These endpoints trust everybody who can open the pipe or socket.
    [Theory]
    [InlineData("/secuvara.ipc.v1.Management/CreateSetupCode")]
    [InlineData("/secuvara.ipc.v1.Management/GetStatus")]
    [InlineData("/secuvara.ipc.v1.SensorGateway/SendEvents")]
    public async Task Local_endpoints_do_not_exist_on_the_network(string path)
    {
        using var client = new PanelClient(Server);
        using var content = new ByteArrayContent([0, 0, 0, 0, 0]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");

        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = content });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Requests_that_another_website_could_send_are_refused()
    {
        using var http = new HttpClient { BaseAddress = Server.PanelAddress };
        using var response = await http.PostAsync("/api/session", new StringContent("{}"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("missingHeader", await PanelClient.ReadErrorAsync(response));
    }

    [Fact]
    public async Task Requests_for_a_foreign_host_name_are_refused()
    {
        using var client = new PanelClient(Server);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/session");
        request.Headers.Host = "attacker.example";

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Responses_forbid_scripts_from_elsewhere()
    {
        using var client = new PanelClient(Server);
        using var response = await client.SendAsync(HttpMethod.Get, "/api/session");
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();

        Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
        Assert.Contains("script-src 'self';", policy, StringComparison.Ordinal);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    private static async Task<HttpStatusCode> StatusAsync(PanelClient client, string method, string path)
    {
        // Values that match nothing, so that no request changes anything.
        var url = RouteParameter().Replace(path, match => match.Value switch
        {
            "{id:long}" or "{actionId:long}" or "{sensorId:long}" => "999999",
            "{id:guid}" or "{alertId:guid}" => $"{Guid.NewGuid()}",
            _ => "none",
        });
        using var response = await client.SendAsync(
            new HttpMethod(method), url, method is "GET" or "DELETE" ? null : new { });
        Assert.True((int)response.StatusCode < 500, $"{method} {path} failed with {response.StatusCode}.");
        return response.StatusCode;
    }

    private List<(string Method, string Path, Permission? Permission)> Endpoints() =>
    [
        .. from endpoint in Server.GetService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
           let path = "/" + endpoint.RoutePattern.RawText!.Trim('/')
           where path.StartsWith("/api", StringComparison.Ordinal)
           let policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy)
           let permission = Enum.GetValues<Permission>().Cast<Permission?>()
               .FirstOrDefault(p => policies.Contains(PanelAuthentication.PolicyName(p!.Value)))
           from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"]
           select (method, path, permission),
    ];

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
