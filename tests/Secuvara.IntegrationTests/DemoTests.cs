using System.Net;
using System.Text.Json;
using Secuvara.Application.Mail;
using Secuvara.Domain.Notifications;
using Secuvara.IntegrationTests.Panel;
using Secuvara.Server.Demo;

namespace Secuvara.IntegrationTests;

public sealed class DemoTests : IAsyncLifetime
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("scv-demo-");
    private RunningServer _demo = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The port 0 lets the system choose a free one.
    public async ValueTask InitializeAsync() =>
        _demo = await RunningServer.StartAsync(DemoHost.Create(_directory.FullName, port: 0, PanelClient.Password));

    public async ValueTask DisposeAsync()
    {
        await _demo.DisposeAsync();
        _directory.Delete(recursive: true);
    }

    [Fact]
    public async Task The_demo_shows_invented_attacks_and_says_so()
    {
        using var client = await SignInAsync("demo");

        Assert.True((await client.GetAsync("/api/session")).GetProperty("isDemo").GetBoolean());
        Assert.True((await client.GetAsync("/api/incidents?open=false")).GetProperty("total").GetInt32() > 30);
        Assert.True((await client.GetAsync("/api/alerts")).GetArrayLength() > 50);

        var worst = (await client.GetAsync("/api/incidents?minimumSeverity=critical")).GetProperty("incidents");
        Assert.Equal(["db-1", "office-1"], worst.EnumerateArray().Select(incident => incident.GetProperty("host").GetString()).Order());

        var stages = (await client.GetAsync("/api/incidents?source=198.51.100.23")).GetProperty("incidents")[0];
        Assert.Equal("persistence", stages.GetProperty("stage").GetString());
    }

    [Fact]
    public async Task Machines_the_network_and_a_test_are_part_of_the_demo()
    {
        using var client = await SignInAsync("demo");

        var machines = (await client.GetAsync("/api/coverage")).GetProperty("machines");
        Assert.Equal(5, machines.GetArrayLength());

        var test = await client.GetAsync("/api/pentests/1");
        Assert.Equal(
            ["detected", "detected", "detected", "missed"],
            test.GetProperty("actions").EnumerateArray().Select(action => action.GetProperty("outcome").GetString()));

        Assert.Contains(
            "unexpected", (await client.GetAsync("/api/network")).GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("203.0.113.77", "HOST-009")]
    [InlineData("203.0.113.140", "NET-001", "HOST-011", "HOST-012")]
    [InlineData("198.51.100.61", "SCAN-001")]
    public async Task What_the_sources_find_is_part_of_the_demo(string source, params string[] rules)
    {
        using var client = await SignInAsync("demo");

        var id = (await client.GetAsync($"/api/incidents?source={source}")).GetProperty("incidents")[0].GetProperty("id").GetInt64();
        var found = (await client.GetAsync($"/api/incidents/{id}")).GetProperty("alerts")
            .EnumerateArray().Select(alert => alert.GetProperty("ruleId").GetString());

        Assert.Subset(found.ToHashSet(), rules.ToHashSet<string?>());
    }

    [Fact]
    public async Task Network_devices_are_part_of_the_demo()
    {
        using var client = await SignInAsync("demo");

        var devices = (await client.GetAsync("/api/coverage")).GetProperty("devices").EnumerateArray().ToList();

        Assert.Equal(["firewall-1", "router-1"], devices.Select(device => device.GetProperty("name").GetString()));
        Assert.All(devices, device => Assert.True(device.GetProperty("canArrive").GetBoolean()));
        Assert.All(devices, device => Assert.NotEqual(JsonValueKind.Null, device.GetProperty("lastMessageAt").ValueKind));
    }

    [Fact]
    public async Task Reports_of_the_demo_are_labelled()
    {
        using var client = await SignInAsync("demo");
        using var response = await client.SendAsync(HttpMethod.Get, "/api/reports/file");

        Assert.StartsWith("secuvara-demo-", response.Content.Headers.ContentDisposition!.FileName, StringComparison.Ordinal);
        Assert.Contains("<h1", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.StartsWith(
            "DEMO: ", (await client.GetAsync("/api/reports/preview")).GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Attacks_go_on_while_the_demo_runs()
    {
        using var client = await SignInAsync("demo");
        var before = (await client.GetAsync("/api/alerts"))[0].GetProperty("id").GetGuid();

        await _demo.GetService<DemoData>().AttackAsync(Token);

        Assert.NotEqual(before, (await client.GetAsync("/api/alerts"))[0].GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task The_demo_sends_no_mail()
    {
        var mail = OutgoingMail.Create(
            "somebody@example.com", string.Empty, MailKind.Notice, MailWriter.WriteTest("en"), DateTimeOffset.UtcNow);
        var server = new MailServer(
            "localhost", 25, MailSecurity.None, CertificateAuthority: null, SignIn: null, "from@example.com", "Secuvara");

        var failure = await _demo.GetService<IMailTransport>().SendAsync(server, mail, Token);

        Assert.Equal(MailFailureCode.Demo, failure?.Code);
    }

    [Fact]
    public async Task An_administrator_of_the_demo_needs_a_second_factor_too()
    {
        using var client = await SignInAsync("admin");

        Assert.Equal("mfaSetupRequired", await client.GetStateAsync());
        await client.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/users");
    }

    [Fact]
    public async Task The_demo_and_a_real_server_run_side_by_side_without_sharing_anything()
    {
        using var endpoint = new TestEndpoint();
        await using var real = await RunningServer.StartAsync(endpoint);
        using var client = new PanelClient(real);
        using var administrator = await PanelClient.SetUpAdministratorAsync(real);

        Assert.False((await client.GetAsync("/api/session")).GetProperty("isDemo").GetBoolean());
        Assert.Equal(0, (await administrator.GetAsync("/api/incidents?open=false")).GetProperty("total").GetInt32());
        Assert.IsNotType<DemoMailTransport>(real.GetService<IMailTransport>());

        // Browsers send the cookies of both to both, because they only look at the name of the machine.
        using var response = await new PanelClient(_demo).SendAsync(
            HttpMethod.Post, "/api/session", new { name = "demo", password = PanelClient.Password, code = (string?)null });
        Assert.StartsWith("secuvara-demo=", response.Headers.GetValues("Set-Cookie").Single(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(8480, "--demo")]
    [InlineData(9000, "--demo", "9000")]
    [InlineData(null, "--demo", "0")]
    [InlineData(null, "--demo", "70000")]
    [InlineData(null, "--demo", "now")]
    [InlineData(null, "9000", "--demo")]
    [InlineData(null, "--demo", "9000", "more")]
    public void The_arguments_say_where_the_demo_listens(int? port, params string[] args)
    {
        Assert.True(DemoOptions.IsWanted(args));
        Assert.Equal(port, DemoOptions.Parse(args)?.Port);
    }

    private async Task<PanelClient> SignInAsync(string name)
    {
        var client = new PanelClient(_demo);
        await client.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Post,
            "/api/session",
            new { name, password = PanelClient.Password, code = (string?)null });
        return client;
    }
}
