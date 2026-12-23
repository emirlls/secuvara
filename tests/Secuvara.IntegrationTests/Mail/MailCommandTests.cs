using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Cli;
using Secuvara.IntegrationTests.Panel;

namespace Secuvara.IntegrationTests.Mail;

/// <summary>The whole server with its command line and panel, against a mail server.</summary>
public sealed class MailCommandTests : PanelTestBase
{
    private const string Address = "ops@example.com";

    private readonly StringBuilder _written = new();

    public MailCommandTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    [Fact]
    public async Task Sets_up_mail_on_the_command_line_and_notifies_in_the_background()
    {
        await using var smtp = new FakeSmtpServer();
        await SetUpAsync(smtp);
        await ExpectAsync(ExitCode.Success, "recipient", "set", Address, "--lang", "tr", "--immediate", "medium");
        await ExpectAsync(ExitCode.Success, "smtp", "test", "--to", Address);
        await ReportFailuresAsync(0, 10);

        await smtp.WaitForMailAsync(mail => mail.Subject?.StartsWith("[Secuvara] Orta:", StringComparison.Ordinal) == true);

        var status = JsonDocument.Parse(await ExpectAsync(ExitCode.Success, "smtp", "status", "--json")).RootElement;
        Assert.True(status.GetProperty("hasPassword").GetBoolean());
        Assert.Equal(Address, status.GetProperty("mails")[0].GetProperty("address").GetString());
        await ExpectAsync(ExitCode.Success, "smtp", "status");
        await ExpectAsync(ExitCode.Success, "config", "show");
        Assert.DoesNotContain(FakeSmtpServer.Password, _written.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detects_while_the_mail_server_is_down_and_sends_once_it_is_back()
    {
        await using var smtp = new FakeSmtpServer();
        await SetUpAsync(smtp);
        await ExpectAsync(ExitCode.Success, "recipient", "set", Address, "--immediate", "medium");
        await smtp.DisposeAsync();
        await ReportFailuresAsync(0, 10);

        Assert.Contains("203.0.113.7", await ExpectAsync(ExitCode.Success, "incidents", "list"), StringComparison.Ordinal);
        while (!(await ExpectAsync(ExitCode.Success, "smtp", "status")).Contains("does not answer", StringComparison.Ordinal))
        {
            await Task.Delay(200, Token);
        }

        await using var recovered = new FakeSmtpServer(smtp.Port);
        await ExpectAsync(ExitCode.Success, "config", "set", "smtp.certificateAuthority", recovered.Authority);
        await ExpectAsync(ExitCode.Success, "smtp", "test", "--to", Address);

        await recovered.WaitForMailAsync(
            mail => mail.Subject?.StartsWith("[Secuvara] Medium:", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task The_password_appears_in_no_answer_of_the_panel()
    {
        await using var smtp = new FakeSmtpServer();
        await SetUpAsync(smtp);
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Put, "/api/mail/password", new { password = FakeSmtpServer.Password });

        foreach (var path in new[] { "/api/mail", "/api/settings", "/api/audit", "/api/overview", "/api/reports/preview" })
        {
            Assert.DoesNotContain(
                "Gizli", (await administrator.GetAsync(path)).ToString(), StringComparison.Ordinal);
        }

        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, "/api/mail/password");
        Assert.False((await administrator.GetAsync("/api/mail")).GetProperty("hasPassword").GetBoolean());
        Assert.Contains(
            (await administrator.GetAsync("/api/audit")).EnumerateArray(),
            entry => entry.GetProperty("action").GetString() == AuditActions.MailPasswordRemoved);
    }

    [Fact]
    public async Task Says_why_a_test_failed()
    {
        await ExpectAsync(ExitCode.InvalidValue, "smtp", "test", "--to", Address);
        await ExpectAsync(ExitCode.InvalidValue, "smtp", "set-password");

        await using var smtp = new FakeSmtpServer();
        await SetUpAsync(smtp);
        smtp.Refusals["AUTH"] = $"535 {FakeSmtpServer.Password} is wrong";

        Assert.Contains("refused the user name", await ExpectAsync(ExitCode.MailNotSent, "smtp", "test", "--to", Address), StringComparison.Ordinal);
        await ExpectAsync(ExitCode.InvalidValue, "smtp", "test", "--to", "nobody");
        await ExpectAsync(ExitCode.Success, "smtp", "delete-password");
        Assert.Contains("There is no password", await ExpectAsync(ExitCode.MailNotSent, "smtp", "test", "--to", Address), StringComparison.Ordinal);
        Assert.DoesNotContain(FakeSmtpServer.Password, _written.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changes_only_what_is_given_about_a_recipient()
    {
        await ExpectAsync(ExitCode.Success, "recipient", "set", Address, "--name", "Ops", "--digest", "weekly");
        await ExpectAsync(ExitCode.Success, "recipient", "set", "OPS@example.com", "--immediate", "never", "--detail", "summary");

        var recipient = JsonDocument.Parse(await ExpectAsync(ExitCode.Success, "recipient", "list", "--json"))
            .RootElement.GetProperty("recipients").EnumerateArray().Single();
        Assert.Equal("""["ops@example.com","Ops","en","never","weekly","summary"]""", JsonSerializer.Serialize(recipient.EnumerateObject().Select(p => p.Value.GetString())));
        Assert.Contains("weekly", await ExpectAsync(ExitCode.Success, "recipient", "list"), StringComparison.Ordinal);

        await ExpectAsync(ExitCode.InvalidValue, "recipient", "set", "nobody");
        await ExpectAsync(ExitCode.InvalidUsage, "recipient", "set", Address, "--immediate", "sometimes");
        await ExpectAsync(ExitCode.Success, "recipient", "remove", Address);
        await ExpectAsync(ExitCode.NotFound, "recipient", "remove", Address);
    }

    [Fact]
    public async Task Writes_reports_to_the_screen_and_to_files()
    {
        await ReportFailuresAsync(0, 10);
        var path = Path.Combine(Endpoint.DataDirectory, "report.csv");

        Assert.Contains("Güvenlik raporu", await ExpectAsync(ExitCode.Success, "report", "generate", "--lang", "tr"), StringComparison.Ordinal);
        await ExpectAsync(ExitCode.Success, "report", "generate", "--period", "30d", "--format", "csv", "--output", path);

        var file = await File.ReadAllBytesAsync(path, Token);
        Assert.True(file.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.Contains("203.0.113.7", Encoding.UTF8.GetString(file), StringComparison.Ordinal);

        await ExpectAsync(ExitCode.InvalidUsage, "report", "generate", "--period", "0d");
        await ExpectAsync(ExitCode.InvalidUsage, "report", "generate", "--period", "week");
        await ExpectAsync(ExitCode.InvalidValue, "report", "generate", "--output", Path.Combine(path, "impossible"));
    }

    [Fact]
    public async Task Downloads_reports_and_records_who_did()
    {
        await ReportFailuresAsync(0, 10);
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);

        using var csv = await administrator.SendAsync(HttpMethod.Get, "/api/reports/file?format=csv&language=tr&days=30");
        using var html = await administrator.SendAsync(HttpMethod.Get, "/api/reports/file?format=html&detail=summary");

        Assert.Equal("attachment", csv.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True((await csv.Content.ReadAsByteArrayAsync(Token)).AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.Contains("Security report", await html.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.Equal(
            2,
            (await administrator.GetAsync("/api/audit")).EnumerateArray()
                .Count(entry => entry.GetProperty("action").GetString() == AuditActions.ReportExported));

        await viewer.GetAsync("/api/reports/preview?days=1&detail=summary&language=tr");
        await viewer.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/reports/file");
        await administrator.ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Get, "/api/reports/file?days=0");
    }

    [Fact]
    public async Task The_panel_manages_recipients()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        var recipient = new { address = Address, name = "Ops", language = "tr", immediateFrom = "high", digest = "weekly", detail = "summary" };
        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Put, "/api/mail/recipients", recipient);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Put, "/api/mail/recipients", new { address = "b@example.com", name = "", language = "en", immediateFrom = (string?)null, digest = "never", detail = "technical" });

        var saved = (await administrator.GetAsync("/api/mail")).GetProperty("recipients");
        Assert.Equal(2, saved.GetArrayLength());
        Assert.Equal(JsonValueKind.Null, saved[0].GetProperty("immediateFrom").ValueKind);
        Assert.Equal("high", saved[1].GetProperty("immediateFrom").GetString());

        using var refused = await administrator.SendAsync(
            HttpMethod.Put, "/api/mail/recipients", new { address = "nobody", name = "", language = "en", immediateFrom = (string?)null, digest = "never", detail = "technical" });
        Assert.Equal("invalidAddress", await PanelClient.ReadErrorAsync(refused));
        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, "/api/mail/recipients/ops%40example.com");
    }

    private async Task SetUpAsync(FakeSmtpServer smtp)
    {
        foreach (var (key, value) in new[]
        {
            ("smtp.host", "localhost"),
            ("smtp.port", $"{smtp.Port}"),
            ("smtp.user", FakeSmtpServer.User),
            ("smtp.senderAddress", FakeSmtpServer.User),
            ("smtp.certificateAuthority", smtp.Authority),
        })
        {
            await ExpectAsync(ExitCode.Success, "config", "set", key, value);
        }

        await ExpectAsync(ExitCode.Success, "smtp", "set-password");
    }

    /// <summary>Returns everything the command wrote.</summary>
    private async Task<string> ExpectAsync(int exitCode, params string[] args)
    {
        using var output = new StringWriter();
        var actual = await CommandLine.RunAsync(
            args, Endpoint.Endpoint, output, output, Token, LocalMachine.Current with { ReadSecret = _ => FakeSmtpServer.Password });
        _written.Append(output);
        Assert.True(exitCode == actual, $"{string.Join(' ', args)} ended with {actual}: {output}");
        return output.ToString();
    }
}
