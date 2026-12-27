using System.Globalization;
using System.Net;
using System.Text.Json;
using Google.Protobuf.WellKnownTypes;
using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Access;
using Secuvara.Cli;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Infrastructure.Storage;
using Secuvara.IntegrationTests.Panel;

namespace Secuvara.IntegrationTests.Threats;

/// <summary>The whole server with its command line and panel, against somebody who publishes a list.</summary>
public sealed class ThreatListTests : PanelTestBase
{
    private const string Lists = "/api/threat-lists";

    public ThreatListTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    [Fact]
    public async Task A_login_from_a_listed_address_becomes_an_incident()
    {
        await using var publisher = await FakeListServer.StartAsync();
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportLoginAsync("203.0.113.5", "anna");
        Assert.Equal(0, await CountAsync(administrator));

        Assert.Contains("2", await RunAsync(ExitCode.Success, "threatlist", "set", "test", publisher.Address), StringComparison.Ordinal);
        await ReportLoginAsync("198.51.100.5", "berta");
        await ReportLoginAsync("192.168.1.5", "carla");
        Assert.Equal(0, await CountAsync(administrator));
        await ReportLoginAsync("203.0.113.6", "dora");

        Assert.Equal(1, await CountAsync(administrator));
        var details = await administrator.GetAsync("/api/incidents/1");
        Assert.Equal("AUTH-005", details.GetProperty("alerts")[0].GetProperty("ruleId").GetString());
        Assert.Equal("test", details.GetProperty("threatLists")[0].GetString());

        await RunAsync(ExitCode.Success, "threatlist", "remove", "TEST");
        await ReportLoginAsync("203.0.113.7", "emma");
        Assert.Equal(1, await CountAsync(administrator));
        Assert.Equal(0, (await administrator.GetAsync("/api/incidents/1")).GetProperty("threatLists").GetArrayLength());
    }

    // Which other addresses a machine connects to is nobody's business.
    [Fact]
    public async Task Only_connections_to_listed_addresses_are_kept()
    {
        await using var publisher = await FakeListServer.StartAsync();
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync(ExitCode.Success, "threatlist", "set", "test", publisher.Address);

        await ReportAsync("net.opened", "198.51.100.5", "browser.exe");
        await using (var context = await Server
            .GetService<IDbContextFactory<SecuvaraDbContext>>().CreateDbContextAsync(Token))
        {
            Assert.False(await context.Events.AnyAsync(Token));
        }

        await ReportAsync("net.opened", "203.0.113.6", "x.exe");

        Assert.Equal(1, await CountAsync(administrator));
        Assert.Equal(
            "NET-001",
            (await administrator.GetAsync("/api/incidents/1")).GetProperty("alerts")[0].GetProperty("ruleId").GetString());
    }

    [Fact]
    public async Task Attempts_from_a_listed_address_are_not_reported_on_their_own()
    {
        await using var publisher = await FakeListServer.StartAsync();
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync(ExitCode.Success, "threatlist", "set", "test", publisher.Address);

        await ReportFailuresAsync(0, 3);

        Assert.Equal(0, await CountAsync(administrator));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "<html>\nSign in\n</html>", "notAList")]
    [InlineData(HttpStatusCode.Found, "203.0.113.1", "refused")]
    [InlineData(HttpStatusCode.NotFound, "203.0.113.1", "refused")]
    public async Task The_last_copy_stays_in_use_when_an_update_fails(HttpStatusCode status, string content, string failure)
    {
        await using var publisher = await FakeListServer.StartAsync();
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync(ExitCode.Success, "threatlist", "set", "test", publisher.Address);

        (publisher.Status, publisher.Content) = (status, content);
        await RunAsync(ExitCode.MailNotSent, "threatlist", "update", "test");

        var list = JsonDocument.Parse(await RunAsync(ExitCode.Success, "threatlist", "list", "--json"))
            .RootElement.GetProperty("threatLists")[0];
        Assert.Equal((failure, 2), (list.GetProperty("failure").GetString(), list.GetProperty("entries").GetInt32()));
        Assert.Equal(1, (await administrator.GetAsync("/api/overview")).GetProperty("failingThreatLists").GetInt32());
        await ReportLoginAsync("203.0.113.6", "dora");
        Assert.Equal(1, await CountAsync(administrator));
    }

    [Fact]
    public async Task The_panel_manages_lists_without_showing_a_key()
    {
        await using var publisher = await FakeListServer.StartAsync();
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "analyst", UserRole.Analyst);
        var list = new { name = "My list", address = publisher.Address };

        await analyst.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Lists);
        await analyst.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Put, Lists, list);
        await administrator.ExpectAsync(HttpStatusCode.OK, HttpMethod.Put, Lists, list);
        await administrator.ExpectAsync(HttpStatusCode.OK, HttpMethod.Post, $"{Lists}/My%20list/update");

        Assert.Equal(2, (await administrator.GetAsync(Lists))[0].GetProperty("entries").GetInt32());

        foreach (var path in new[] { Lists, "/api/audit" })
        {
            Assert.DoesNotContain(
                FakeListServer.Key, (await administrator.GetAsync(path)).ToString(), StringComparison.Ordinal);
        }

        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Lists}/My%20list");
        Assert.Equal(0, (await administrator.GetAsync(Lists)).GetArrayLength());
    }

    [Theory]
    [InlineData(ExitCode.InvalidValue, "set", "test", "http://lists.example.com/all.txt")]
    [InlineData(ExitCode.InvalidValue, "set", "/", "https://lists.example.com/all.txt")]
    [InlineData(ExitCode.NotFound, "update", "test")]
    [InlineData(ExitCode.NotFound, "remove", "test")]
    [InlineData(ExitCode.MailNotSent, "set", "test", "http://127.0.0.1:1/all.txt")]
    public async Task The_command_line_says_what_is_wrong(int exitCode, params string[] args) =>
        await RunAsync(exitCode, ["threatlist", .. args]);

    private static async Task<int> CountAsync(PanelClient client) =>
        (await client.GetAsync("/api/incidents")).GetProperty("total").GetInt32();

    // Each account signs in only once, because a second place would be worth an incident of its own.
    private Task ReportLoginAsync(string ip, string user) => ReportAsync("auth.success", ip, user);

    private async Task ReportAsync(string type, string ip, string name)
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        var request = new SendEventsRequest { Source = "journal/sshd", Host = "server-1", Position = name };
        var message = new Event
        {
            Type = type,
            OccurredAt = DateTime.UtcNow.ToTimestamp(),
            SourceRef = name,
            SourceIp = ip,
            User = name,
            Excerpt = "text",
        };

        if (type == "net.opened")
        {
            message.Target = name;
        }

        request.Events.Add(message);
        await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(request, cancellationToken: Token);
    }

    private async Task<string> RunAsync(int exitCode, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var actual = await CommandLine.RunAsync(args, Endpoint.Endpoint, output, error, Token);

        Assert.True(exitCode == actual, $"{actual}: {error}");
        return output.ToString();
    }
}
