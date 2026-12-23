using System.Net;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Cli;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelSettingsTests : PanelTestBase
{
    [Fact]
    public async Task A_change_on_the_command_line_appears_in_the_panel()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);

        Assert.Equal(ExitCode.Success, (await RunAsync("config", "set", "retention.events", "7")).ExitCode);

        Assert.Equal("7", Value(await administrator.GetAsync("/api/settings"), "retention.events"));
        var entry = (await administrator.GetAsync("/api/audit"))[0];
        Assert.Equal(AuditActions.SettingChanged, entry.GetProperty("action").GetString());
        Assert.StartsWith("cli:", entry.GetProperty("actor").GetString(), StringComparison.Ordinal);
        Assert.Equal("3", entry.GetProperty("before").GetString());
        Assert.Equal("7", entry.GetProperty("after").GetString());
    }

    [Fact]
    public async Task A_change_in_the_panel_appears_on_the_command_line()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);

        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Put, "/api/settings", Change(0, "language", "tr"));

        Assert.Equal("tr", (await RunAsync("config", "get", "language")).Output.Trim());
    }

    [Fact]
    public async Task Nobody_overwrites_a_change_they_have_not_seen()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync("config", "set", "retention.events", "7");

        await administrator.ExpectAsync(
            HttpStatusCode.Conflict, HttpMethod.Put, "/api/settings", Change(0, "retention.events", "9"));

        Assert.Equal("7", (await RunAsync("config", "get", "retention.events")).Output.Trim());
    }

    [Theory]
    [InlineData("retention.events", "0")]
    [InlineData("retention.events", "31")]
    [InlineData("retention.events", "many")]
    [InlineData("theme", "hacker")]
    public async Task Values_that_make_no_sense_are_refused_everywhere(string key, string value)
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);

        await administrator.ExpectAsync(
            HttpStatusCode.BadRequest, HttpMethod.Put, "/api/settings", Change(0, key, value));
        Assert.Equal(ExitCode.InvalidValue, (await RunAsync("config", "set", key, value)).ExitCode);
    }

    [Theory]
    [InlineData("config", "set", "nonsense", "1")]
    [InlineData("config", "get", "nonsense")]
    [InlineData("rules", "disable", "NONE-001")]
    [InlineData("user", "reset-mfa", "nobody")]
    [InlineData("user", "disable", "nobody")]
    public async Task Unknown_things_have_their_own_exit_code(params string[] args) =>
        Assert.Equal(ExitCode.NotFound, (await RunAsync(args)).ExitCode);

    [Fact]
    public async Task A_disabled_rule_reports_nothing_until_it_is_enabled_again()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync("rules", "disable", "AUTH-001");
        await ReportFailuresAsync(0, 12);
        Assert.Equal(0, (await administrator.GetAsync("/api/incidents")).GetProperty("total").GetInt32());

        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Put, "/api/rules/AUTH-001", new { isEnabled = true });
        await ReportFailuresAsync(12, 1);

        Assert.Equal(1, (await administrator.GetAsync("/api/incidents")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_setup_code_from_the_command_line_opens_the_panel()
    {
        var output = (await RunAsync("user", "setup-code")).Output;
        var code = output.Split('\n').Last(line => line.Trim().Length > 0).Trim();
        using var client = new PanelClient(Server);

        await client.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Post,
            "/api/setup",
            new { setupCode = code, name = "admin", password = PanelClient.Password });

        Assert.Contains("admin", (await RunAsync("user", "list")).Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_command_line_can_lock_out_a_user_but_not_the_last_administrator()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);

        Assert.Equal(ExitCode.Success, (await RunAsync("user", "disable", "viewer")).ExitCode);
        Assert.Equal(ExitCode.InvalidValue, (await RunAsync("user", "disable", "admin")).ExitCode);

        Assert.Equal("signedOut", await viewer.GetStateAsync());
        Assert.Equal("signedIn", await administrator.GetStateAsync());
    }

    private static object Change(int version, string key, string value) =>
        new { version, values = new Dictionary<string, string> { [key] = value } };

    private static string? Value(JsonElement settings, string key) =>
        settings.GetProperty("settings").EnumerateArray()
            .Single(setting => setting.GetProperty("key").GetString() == key).GetProperty("value").GetString();

    private async Task<(int ExitCode, string Output)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        return (await CommandLine.RunAsync(args, Endpoint.Endpoint, output, error, Token), output.ToString());
    }
}
