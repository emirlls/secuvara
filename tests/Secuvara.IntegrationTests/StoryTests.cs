using System.Net;
using System.Text.Json;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Application.Access;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.IntegrationTests.Panel;

namespace Secuvara.IntegrationTests;

/// <summary>From traces in different logs to one incident.</summary>
public sealed class StoryTests : PanelTestBase
{
    private const string Attacker = "203.0.113.7";

    private readonly DateTime _start = DateTime.UtcNow.AddHours(-1);
    private int _next;

    [Fact]
    public async Task A_guessed_password_and_what_the_account_did_next_are_one_incident()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        await GuessPasswordAsync("anna");
        await SendAsync("journal/accounts", Trace("account.administrator-added", 60, user: "anna", target: "mallory"));
        await SendAsync("files/autostart", Trace("host.task-added", 90, user: "anna", target: "job"));

        var story = await client.GetAsync("/api/incidents/1");
        Assert.Equal(["AUTH-001", "AUTH-003", "HOST-001", "HOST-003"], Rules(story));
        Assert.Equal("persistence", story.GetProperty("incident").GetProperty("stage").GetString());
        Assert.Equal(1, await CountAsync(client));
    }

    // Both start with the first wrong password, so only the end says which one came first.
    [Fact]
    public async Task Findings_that_start_together_are_listed_in_the_order_in_which_they_were_made()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        const int Attackers = 12;

        await SendAsync("journal/sshd", [.. Enumerable.Range(1, Attackers).SelectMany(attacker =>
        {
            var (ip, user) = ($"203.0.113.{attacker}", $"user{attacker}");
            return Enumerable.Range(0, 10).Select(i => Trace("auth.failure", 10 + i, ip, user))
                .Append(Trace("auth.success", 30, ip, user));
        })]);

        for (var id = 1; id <= Attackers; id++)
        {
            Assert.Equal(["AUTH-001", "AUTH-003"], Rules(await client.GetAsync($"/api/incidents/{id}")));
        }
    }

    [Fact]
    public async Task Another_account_is_another_story()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        await GuessPasswordAsync("anna");
        await SendAsync("journal/accounts", Trace("account.administrator-added", 60, user: "bert", target: "carla"));

        Assert.Equal(2, await CountAsync(client));
    }

    // The folder is only looked at now and then, so the request may arrive before the file.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_uploaded_script_its_use_and_its_commands_are_one_incident(bool isFileFirst)
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        var file = Trace("file.script", 10, user: "www-data", file: "/var/www/shop/uploads/x.php");
        var request = Trace("http.request", 20, ip: Attacker);
        request.Web = new Secuvara.Contracts.Ipc.V1.WebRequest { Method = "GET", Target = "/uploads/x.php?cmd=id", Status = 200 };

        await SendAsync("files/web", isFileFirst ? file : request);
        await SendAsync("web/nginx", isFileFirst ? request : file);
        await SendAsync("processes/webserver", Trace("process.web-server-shell", 21, user: "www-data", target: "/bin/sh"));

        var story = await client.GetAsync("/api/incidents/1");
        Assert.Equal(["HOST-004", "HOST-005", "WEB-006"], Rules(story).Order());
        Assert.Equal(Attacker, story.GetProperty("incident").GetProperty("sourceIp").GetString());
        Assert.Equal(1, await CountAsync(client));
    }

    [Fact]
    public async Task Scripts_outside_of_upload_folders_are_not_reported()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        await SendAsync("files/web", Trace("file.script", 0, user: "deploy", file: "/var/www/shop/index.php"));

        Assert.Equal(0, await CountAsync(client));
    }

    [Fact]
    public async Task A_port_scan_and_a_login_attempt_from_the_same_source_are_one_incident()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        await SendAsync("firewall/linux", [.. Enumerable.Range(1, 8).Select(i =>
            Trace("net.blocked", i, ip: Attacker, target: $"tcp/{i}"))]);
        await GuessPasswordAsync("anna");

        Assert.Equal(["SCAN-001", "AUTH-001", "AUTH-003"], Rules(await client.GetAsync("/api/incidents/1")));
    }

    [Fact]
    public async Task A_finding_that_only_looked_related_gets_its_own_incident()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await GuessPasswordAsync("anna");
        await SendAsync("journal/accounts", Trace("account.administrator-added", 60, user: "anna", target: "carla"));
        var alert = (await client.GetAsync("/api/incidents/1")).GetProperty("alerts").EnumerateArray()
            .Single(a => a.GetProperty("ruleId").GetString() == "HOST-001").GetProperty("id").GetString();

        await client.ExpectAsync(HttpStatusCode.OK, HttpMethod.Post, $"/api/incidents/1/alerts/{alert}/separate");

        var first = await client.GetAsync("/api/incidents/1");
        var second = await client.GetAsync("/api/incidents/2");
        Assert.Equal(["AUTH-001", "AUTH-003"], Rules(first));
        Assert.Equal("access", first.GetProperty("incident").GetProperty("stage").GetString());
        Assert.Equal(["HOST-001"], Rules(second));
        Assert.Equal(1, Assert.Single(second.GetProperty("related").EnumerateArray()).GetProperty("id").GetInt64());
        Assert.Contains(
            "incident.separated", (await client.GetAsync("/api/audit")).GetRawText(), StringComparison.Ordinal);

        // What still happens belongs to the incident that has the finding now.
        await SendAsync("journal/accounts", Trace("account.administrator-added", 70, user: "anna", target: "dora"));
        var continued = await client.GetAsync("/api/incidents/2");
        Assert.Equal(2, continued.GetProperty("alerts")[0].GetProperty("eventCount").GetInt32());
        Assert.Equal(2, continued.GetProperty("alerts")[0].GetProperty("evidence").GetArrayLength());
    }

    [Fact]
    public async Task The_only_finding_of_an_incident_cannot_be_separated()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        var alert = (await client.GetAsync("/api/incidents/1")).GetProperty("alerts")[0].GetProperty("id").GetString();

        foreach (var path in new[] { $"1/alerts/{alert}", $"1/alerts/{Guid.NewGuid()}", $"9/alerts/{alert}" })
        {
            await client.ExpectAsync(
                HttpStatusCode.NotFound, HttpMethod.Post, $"/api/incidents/{path}/separate");
        }
    }

    [Fact]
    public async Task A_viewer_cannot_separate_findings()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);

        await viewer.ExpectAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/incidents/1/alerts/{Guid.NewGuid()}/separate");
    }

    private static IEnumerable<string?> Rules(JsonElement details) =>
        [.. details.GetProperty("alerts").EnumerateArray().Select(alert => alert.GetProperty("ruleId").GetString())];

    private static async Task<int> CountAsync(PanelClient client) =>
        (await client.GetAsync("/api/incidents")).GetProperty("total").GetInt32();

    private Task GuessPasswordAsync(string user) => SendAsync(
        "journal/sshd",
        [
            .. Enumerable.Range(0, 10).Select(i => Trace("auth.failure", 10 + i, Attacker, user)),
            Trace("auth.success", 30, Attacker, user),
        ]);

    private Event Trace(
        string type, int second, string? ip = null, string? user = null, string? target = null, string? file = null)
    {
        var trace = new Event
        {
            Type = type,
            OccurredAt = _start.AddSeconds(second).ToTimestamp(),
            SourceRef = $"{++_next}",
        };

        if (ip is not null)
        {
            trace.SourceIp = ip;
        }

        if (user is not null)
        {
            trace.User = user;
        }

        if (target is not null)
        {
            trace.Target = target;
        }

        if (file is not null)
        {
            trace.File = file;
        }

        return trace;
    }

    private async Task SendAsync(string source, params Event[] events)
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(
            new SendEventsRequest { Source = source, Host = "server-1", Position = $"{_next}", Events = { events } },
            cancellationToken: Token);
    }
}
