using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Cli;
using Secuvara.IntegrationTests.Panel;

namespace Secuvara.IntegrationTests.Webhooks;

/// <summary>The whole server with its command line and panel, against a chat.</summary>
public sealed class WebhookCommandTests : PanelTestBase
{
    private readonly StringBuilder _written = new();

    public WebhookCommandTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    [Fact]
    public async Task Sets_up_a_webhook_on_the_command_line_and_notifies_in_the_background()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await ExpectAsync(ExitCode.Success, chat.Address, "webhook", "set", "ops", "--kind", "generic", "--immediate", "medium");

        // Keeps the address and everything that is not mentioned.
        await ExpectAsync(ExitCode.Success, null, "webhook", "set", "OPS", "--lang", "tr");
        await ReportFailuresAsync(0, 10);

        Assert.StartsWith(
            "Orta: ", (await chat.WaitForMessageAsync()).GetProperty("title").GetString(), StringComparison.Ordinal);
        await ExpectAsync(ExitCode.Success, null, "webhook", "test", "ops");
        await ExpectAsync(ExitCode.Success, null, "webhook", "list");
        var listed = JsonDocument.Parse(await ExpectAsync(ExitCode.Success, null, "webhook", "list", "--json"))
            .RootElement.GetProperty("webhooks")[0];
        Assert.Equal(
            ("ops", "generic", "tr", "medium"),
            (listed.GetProperty("name").GetString(), listed.GetProperty("kind").GetString(),
                listed.GetProperty("language").GetString(), listed.GetProperty("immediateFrom").GetString()));
        await ExpectAsync(ExitCode.Success, null, "webhook", "remove", "ops");
        Assert.DoesNotContain(FakeWebhookServer.Secret, _written.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Says_what_is_wrong()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await ExpectAsync(ExitCode.InvalidUsage, chat.Address, "webhook", "set", "ops");
        await ExpectAsync(ExitCode.InvalidValue, "http://chat.example.com", "webhook", "set", "ops", "--kind", "slack");
        await ExpectAsync(ExitCode.InvalidValue, "", "webhook", "set", "ops", "--kind", "slack");
        await ExpectAsync(ExitCode.NotFound, null, "webhook", "test", "ops");
        await ExpectAsync(ExitCode.NotFound, null, "webhook", "remove", "ops");

        await ExpectAsync(ExitCode.Success, chat.Address, "webhook", "set", "ops", "--kind", "slack");
        chat.Status = HttpStatusCode.Forbidden;
        await ExpectAsync(ExitCode.MailNotSent, null, "webhook", "test", "ops");
        Assert.Contains("HTTP 403", _written.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_panel_manages_webhooks_without_ever_showing_their_address()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "analyst", UserRole.Analyst);
        var webhook = new
        {
            name = "Security team",
            kind = "teams",
            address = chat.Address,
            language = "en",
            immediateFrom = "high",
            detail = "summary",
        };
        await analyst.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/webhooks");
        await analyst.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Put, "/api/webhooks", webhook);
        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Put, "/api/webhooks", webhook);
        await administrator.ExpectAsync(
            HttpStatusCode.OK, HttpMethod.Post, "/api/webhooks/Security%20team/test");
        Assert.Single(chat.Messages);

        foreach (var path in new[] { "/api/webhooks", "/api/audit", "/api/overview" })
        {
            Assert.DoesNotContain(
                FakeWebhookServer.Secret, (await administrator.GetAsync(path)).ToString(), StringComparison.Ordinal);
        }

        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, "/api/webhooks/Security%20team");
        Assert.Equal(0, (await administrator.GetAsync("/api/webhooks")).GetArrayLength());
    }

    private async Task<string> ExpectAsync(int expected, string? secret, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var machine = LocalMachine.Current with
        {
            ReadSecret = _ => secret ?? throw new InvalidOperationException("Nobody should be asked."),
        };
        var exitCode = await CommandLine.RunAsync(args, Endpoint.Endpoint, output, error, Token, machine);
        _written.Append(output).Append(error);

        Assert.True(expected == exitCode, $"{exitCode}: {error}");
        return output.ToString();
    }
}
