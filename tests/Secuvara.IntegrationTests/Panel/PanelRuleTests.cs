using System.Net;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Cli;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelRuleTests : PanelTestBase
{
    private const string Exceptions = "/api/rules/exceptions";

    [Fact]
    public async Task An_excepted_address_is_not_reported_and_others_still_are()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, Exceptions, Exception("AUTH-001", source: "203.0.113.7"));

        await ReportFailuresAsync(0, 12);
        Assert.Equal(0, await CountIncidentsAsync(administrator));

        await ReportFailuresAsync(0, 12, ip: "198.51.100.9");
        Assert.Equal(1, await CountIncidentsAsync(administrator));

        var rule = await FindRuleAsync(administrator, "AUTH-001");
        Assert.Equal(1, rule.GetProperty("exceptions").GetInt32());

        var entry = (await administrator.GetAsync("/api/audit"))[0];
        Assert.Equal(AuditActions.RuleExceptionAdded, entry.GetProperty("action").GetString());
        Assert.Equal("#1 203.0.113.7/32: Known scanner", entry.GetProperty("after").GetString());
    }

    [Fact]
    public async Task An_attack_is_reported_again_after_its_exception_was_removed()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await RunAsync(ExitCode.Success, "rules", "exception", "add", "AUTH-001", "--source", "203.0.113.7", "--reason", "Test");
        await ReportFailuresAsync(0, 12);

        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Exceptions}/1");
        await administrator.ExpectAsync(HttpStatusCode.NotFound, HttpMethod.Delete, $"{Exceptions}/1");
        await ReportFailuresAsync(12, 1);
        Assert.Equal(1, await CountIncidentsAsync(administrator));

        // The audit log must not mention two exceptions by the same number.
        await RunAsync(ExitCode.Success, "rules", "exception", "add", "AUTH-001", "--user", "backup", "--reason", "Test");
        Assert.Equal(2, (await administrator.GetAsync(Exceptions))[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task A_changed_threshold_applies_until_it_is_reset()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Put, "/api/rules/AUTH-001/threshold", new { count = 20, minutes = 5 });
        await ReportFailuresAsync(0, 19);
        Assert.Equal(0, await CountIncidentsAsync(administrator));

        var rule = await FindRuleAsync(administrator, "AUTH-001");
        Assert.Equal(20, rule.GetProperty("threshold").GetProperty("count").GetInt32());
        Assert.Equal(10, rule.GetProperty("originalThreshold").GetProperty("count").GetInt32());

        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, "/api/rules/AUTH-001/threshold");
        await ReportFailuresAsync(19, 1);
        Assert.Equal(1, await CountIncidentsAsync(administrator));

        var entry = (await administrator.GetAsync("/api/audit"))[0];
        Assert.Equal(AuditActions.RuleThresholdChanged, entry.GetProperty("action").GetString());
        Assert.Equal("20 / 5 min", entry.GetProperty("before").GetString());
    }

    [Fact]
    public async Task Analysts_make_exceptions_but_do_not_change_rules()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "analyst", UserRole.Analyst);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);

        await analyst.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, Exceptions, Exception("AUTH-001", source: "203.0.113.7"));
        await analyst.ExpectAsync(
            HttpStatusCode.Forbidden, HttpMethod.Put, "/api/rules/AUTH-001/threshold", new { count = 20, minutes = 5 });
        await viewer.ExpectAsync(
            HttpStatusCode.Forbidden, HttpMethod.Post, Exceptions, Exception("AUTH-001", source: "203.0.113.7"));
        await viewer.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, Exceptions);
    }

    [Theory]
    [InlineData("nothingExcepted", null, null, null, "Known")]
    [InlineData("invalidExceptionSource", "10.0.0.0/8", null, null, "Known")]
    [InlineData("invalidExceptionSource", "server", null, null, "Known")]
    [InlineData("invalidTarget", null, null, "/*", "Known")]
    [InlineData("invalidTarget", null, null, "/*/a", "Known")]
    [InlineData("noReason", "10.0.0.1", null, null, " ")]
    [InlineData("alreadyExpired", "10.0.0.1", null, null, "Known", "2020-01-01T00:00:00Z")]
    public async Task Exceptions_that_hide_too_much_or_say_too_little_are_refused(
        string error, string? source, string? user, string? target, string reason, string? expiresAt = null)
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);

        using var answer = await administrator.SendAsync(
            HttpMethod.Post, Exceptions, new { ruleId = "AUTH-001", source, user, target, reason, expiresAt });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Equal(error, await PanelClient.ReadErrorAsync(answer));
    }

    [Theory]
    [InlineData(ExitCode.NotFound, "rules", "threshold", "NONE-001", "--reset")]
    [InlineData(ExitCode.NotFound, "rules", "exception", "remove", "7")]
    [InlineData(ExitCode.NotFound, "rules", "exception", "add", "NONE-001", "--user", "a", "--reason", "b")]
    [InlineData(ExitCode.InvalidValue, "rules", "threshold", "WEB-003", "--count", "5", "--minutes", "5")]
    [InlineData(ExitCode.InvalidValue, "rules", "threshold", "AUTH-001", "--count", "1", "--minutes", "5")]
    [InlineData(ExitCode.InvalidValue, "rules", "threshold", "AUTH-001", "--count", "10", "--minutes", "61")]
    [InlineData(ExitCode.InvalidValue, "rules", "exception", "add", "AUTH-001", "--reason", "b")]
    public async Task The_command_line_says_what_is_wrong(int exitCode, params string[] args) =>
        await RunAsync(exitCode, args);

    [Fact]
    public async Task The_command_line_shows_what_was_adapted()
    {
        await RunAsync(ExitCode.Success, "rules", "threshold", "AUTH-001", "--count", "20", "--minutes", "5");
        await RunAsync(
            ExitCode.Success,
            "rules", "exception", "add", "WEB-002", "--source", "10.0.0.0/24", "--target", "/old/*",
            "--reason", "Moved pages", "--until", "2099-01-01T00:00Z");

        var rules = JsonDocument.Parse(await RunAsync(ExitCode.Success, "rules", "list", "--json")).RootElement
            .GetProperty("rules").EnumerateArray().ToDictionary(rule => rule.GetProperty("id").GetString()!);
        Assert.Equal(20, rules["AUTH-001"].GetProperty("threshold").GetProperty("count").GetInt32());
        Assert.Equal(1, rules["WEB-002"].GetProperty("exceptions").GetInt32());
        Assert.False(rules["WEB-003"].TryGetProperty("threshold", out _));

        var exceptions = await RunAsync(ExitCode.Success, "rules", "exception", "list");
        Assert.Contains("10.0.0.0/24 + /old/*", exceptions, StringComparison.Ordinal);
        Assert.Contains("Moved pages", exceptions, StringComparison.Ordinal);
    }

    private static object Exception(string ruleId, string source) => new { ruleId, source, reason = "Known scanner" };

    private static async Task<int> CountIncidentsAsync(PanelClient client) =>
        (await client.GetAsync("/api/incidents")).GetProperty("total").GetInt32();

    private static async Task<JsonElement> FindRuleAsync(PanelClient client, string id) =>
        (await client.GetAsync("/api/rules")).EnumerateArray().Single(rule => rule.GetProperty("id").GetString() == id);

    private async Task<string> RunAsync(int exitCode, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var actual = await CommandLine.RunAsync(args, Endpoint.Endpoint, output, error, Token);

        Assert.True(exitCode == actual, $"{actual}: {error}");
        return output.ToString();
    }
}
