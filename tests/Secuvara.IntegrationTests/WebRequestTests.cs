using Google.Protobuf.WellKnownTypes;
using Grpc.Net.Client;
using Secuvara.Application.Access;
using Secuvara.Application.Incidents;
using Secuvara.Application.Settings;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

/// <summary>From a request in the log of a web server to an incident.</summary>
public sealed class WebRequestTests : IAsyncLifetime
{
    private readonly TestEndpoint _test = new();
    private RunningServer _server = null!;
    private GrpcChannel _channel = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _server = await RunningServer.StartAsync(_test);
        _channel = IpcChannel.Create(_test.Endpoint);
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        await _server.DisposeAsync();
        _test.Dispose();
    }

    [Fact]
    public async Task An_attack_becomes_an_incident_with_masked_evidence()
    {
        await SendAsync(Request(1, "/item?id=1+union+select+1&session=secret"));

        var incident = await FindAsync(1);

        Assert.Equal("203.0.113.7", incident!.Incident.SourceIp);
        Assert.Equal("WEB-003", Assert.Single(incident.Alerts).RuleId);
        Assert.Equal("GET /item?id=1+union+select+1&session=*** 200", Assert.Single(incident.Evidence).Excerpt);
    }

    [Fact]
    public async Task One_request_can_cause_several_alerts_but_counts_once_when_it_is_repeated()
    {
        var request = Request(1, "/item?id=1+union+select+1", "sqlmap/1.8");

        await SendAsync(request);
        await SendAsync(request);

        var alerts = (await FindAsync(1))!.Alerts;
        Assert.Equal(["WEB-001", "WEB-003"], alerts.Select(alert => alert.RuleId).Order());
        Assert.All(alerts, alert => Assert.Equal(1, alert.EventCount));
    }

    [Fact]
    public async Task Ordinary_requests_leave_no_trace()
    {
        await SendAsync([.. Enumerable.Range(0, 200).Select(i => Request(i, $"/page/{i}"))]);

        Assert.Null(await FindAsync(1));
    }

    [Theory]
    [InlineData("", "10.0.0.1")]
    [InlineData("10.0.0.0/8", "198.51.100.1")]
    public async Task The_real_client_is_only_believed_when_the_proxy_is_trusted(string trusted, string expected)
    {
        await ChangeAsync("web.trustedProxies", trusted);
        var request = Request(1, "/../etc/passwd");
        request.SourceIp = "10.0.0.1";
        request.Web.ForwardedFor = "198.51.100.1";

        await SendAsync(request);

        Assert.Equal(expected, (await FindAsync(1))!.Incident.SourceIp);
    }

    [Theory]
    [InlineData("10.0.0.1", "10.0.0.1")]
    [InlineData(" 10.0.0.0/8 ,2001:db8::/32", "10.0.0.0/8, 2001:db8::/32")]
    [InlineData("", "")]
    public async Task Proxies_are_saved_in_one_form(string value, string saved)
    {
        Assert.Equal(SettingsChangeStatus.Saved, await ChangeAsync("web.trustedProxies", value));

        var settings = (await _server.GetService<SettingsAdministration>().GetAsync(Token)).Values;
        Assert.Equal(saved, SettingDefinition.Find("web.trustedProxies")!.Get(settings));
    }

    // Trusting everybody would let every attacker choose their own address.
    [Theory]
    [InlineData("proxy.example.com")]
    [InlineData("10.0.0.0/99")]
    [InlineData("10.0.0.1,,10.0.0.2")]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    public async Task Refuses_proxies_that_make_no_sense(string value) =>
        Assert.Equal(SettingsChangeStatus.Invalid, await ChangeAsync("web.trustedProxies", value));

    private static Event Request(int number, string target, string? userAgent = null)
    {
        var web = new WebRequest { Method = "GET", Target = target, Status = 200 };

        if (userAgent is not null)
        {
            web.UserAgent = userAgent;
        }

        return new Event
        {
            Type = "http.request",
            OccurredAt = DateTime.UtcNow.ToTimestamp(),
            SourceRef = $"{number}",
            SourceIp = "203.0.113.7",
            Web = web,
        };
    }

    private async Task SendAsync(params Event[] events) =>
        await new SensorGateway.SensorGatewayClient(_channel).SendEventsAsync(
            new SendEventsRequest { Source = "web/nginx", Host = "server-1", Position = "p", Events = { events } },
            cancellationToken: Token);

    private Task<Application.Incidents.IncidentDetails?> FindAsync(long id) =>
        _server.GetService<IIncidentReader>().FindAsync(id, Token);

    private async Task<SettingsChangeStatus> ChangeAsync(string key, string value) =>
        (await _server.GetService<SettingsAdministration>().ChangeAsync(
            Actor.FromCommandLine("test"), new Dictionary<string, string> { [key] = value }, seenVersion: null, Token)).Status;
}
