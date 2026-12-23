using System.Text;
using Microsoft.Data.Sqlite;
using Secuvara.Application.Audit;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Settings;

namespace Secuvara.IntegrationTests.Mail;

public sealed class MailDeliveryTests : MailTestBase
{
    [Fact]
    public async Task Detection_goes_on_while_the_server_is_down_and_the_queue_recovers()
    {
        var port = Smtp.Port;
        await AddRecipientAsync("a@example.com");
        await Smtp.DisposeAsync();

        for (var i = 1; i <= 5; i++)
        {
            await AttackAsync($"203.0.113.{i}");
            await RunMailAsync();
            Time.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Equal(5, (await Get<IIncidentReader>().ListAsync(10, Token)).Count);
        Assert.Equal(new MailCounts(5, 5, 0), (await Get<MailAdministration>().GetStatusAsync(Token)).Counts);
        Assert.Equal(MailFailureCode.Unreachable, (await ListAsync())[0].Failure);

        await RestartAsync();
        await using var recovered = new FakeSmtpServer(port);
        await ConfigureAsync(new() { ["smtp.certificateAuthority"] = recovered.Authority });
        Time.Advance(TimeSpan.FromHours(1));
        await RunMailAsync();

        Assert.Equal(5, recovered.Mails.Count);
        Assert.Equal(5, recovered.Mails.Select(mail => mail.MessageId).Distinct().Count());
        Assert.Equal(new MailCounts(0, 0, 0), (await Get<MailAdministration>().GetStatusAsync(Token)).Counts);
    }

    [Fact]
    public async Task A_successful_test_resumes_the_queue_at_once()
    {
        await AddRecipientAsync("a@example.com");
        Smtp.Refusals["AUTH"] = "535 no";
        await AttackAsync();
        await RunMailAsync();
        await RunMailAsync();
        Assert.Equal((1, MailFailureCode.SignInRefused), ((await ListAsync())[0].Attempts, (await ListAsync())[0].Failure));

        Smtp.Refusals.Clear();
        Assert.Equal(TestStatus.Sent, (await Get<MailAdministration>().SendTestAsync("b@example.com", "tr", Token)).Status);
        await RunMailAsync();

        Assert.Equal(["[Secuvara] Deneme", "[Secuvara] Medium: Many failed logins from one source (server-1)"], Smtp.Mails.Select(m => m.Subject));
    }

    [Fact]
    public async Task One_refused_recipient_does_not_stop_the_others()
    {
        await AddRecipientAsync("a@example.com");
        await AddRecipientAsync("b@example.com");
        Smtp.Refusals["RCPT TO:<a@"] = "550 no such user";
        await AttackAsync();
        await RunMailAsync();

        Assert.Contains("b@example.com", Assert.Single(Smtp.Mails).To.ToString(), StringComparison.Ordinal);
        var failed = (await ListAsync()).Single(mail => mail.RecipientAddress == "a@example.com");
        Assert.Equal((MailState.Failed, MailFailureCode.RecipientRefused), (failed.State, failed.Failure));
        Assert.Contains("550", failed.FailureDetail, StringComparison.Ordinal);

        Smtp.Refusals.Clear();
        Assert.True(await Get<MailAdministration>().RetryAsync(failed.Id, Token));
        await RunMailAsync();
        Assert.Equal(2, Smtp.Mails.Count);
        Assert.False(await Get<MailAdministration>().RetryAsync(failed.Id, Token));
    }

    [Fact]
    public async Task An_unknown_certificate_is_refused_before_the_password_is_sent()
    {
        await ConfigureAsync(new() { ["smtp.certificateAuthority"] = "" });

        Assert.Equal(MailFailureCode.CertificateRefused, await TestAsync());
        Assert.DoesNotContain(Smtp.ReadableCommands, command => command.StartsWith("AUTH", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_certificate_for_another_name_is_refused_even_from_a_trusted_authority()
    {
        await using var other = new FakeSmtpServer(name: "other.example.com");
        await ConfigureAsync(new() { ["smtp.port"] = $"{other.Port}", ["smtp.certificateAuthority"] = other.Authority });

        Assert.Equal(MailFailureCode.CertificateRefused, await TestAsync());
    }

    [Fact]
    public async Task Encryption_cannot_be_talked_away()
    {
        await using var other = new FakeSmtpServer { OffersEncryption = false };
        await ConfigureAsync(new() { ["smtp.port"] = $"{other.Port}" });

        Assert.Equal(MailFailureCode.EncryptionUnavailable, await TestAsync());
        Assert.DoesNotContain(other.ReadableCommands, command => command.StartsWith("AUTH", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_encryption_mail_is_sent_but_never_the_password()
    {
        await ConfigureAsync(new() { ["smtp.security"] = "none" });
        Assert.Equal(MailFailureCode.PasswordNeedsEncryption, await TestAsync());

        await ConfigureAsync(new() { ["smtp.user"] = "" });
        Assert.Null(await TestAsync());
        Assert.False((await Get<MailAdministration>().GetStatusAsync(Token)).IsEncrypted);
    }

    [Fact]
    public async Task The_password_is_not_sent_to_another_server_than_it_was_entered_for()
    {
        await ConfigureAsync(new() { ["smtp.host"] = "127.0.0.1" });

        Assert.Equal(MailFailureCode.PasswordMissing, await TestAsync());
        Assert.False((await Get<MailAdministration>().GetStatusAsync(Token)).HasPassword);
        Assert.Empty(Smtp.ReadableCommands);
    }

    [Fact]
    public async Task The_password_is_neither_in_the_database_nor_in_failures_or_the_audit_log()
    {
        await ConfigureAsync(new() { ["smtp.user"] = "somebody-else" });
        await AddRecipientAsync("a@example.com");
        await AttackAsync();
        await RunMailAsync();
        var mail = Assert.Single(await ListAsync());
        Assert.Equal((MailFailureCode.SignInRefused, null), (mail.Failure, mail.FailureDetail));

        Assert.All(
            await Get<IAuditLog>().ListAsync(null, 100, Token),
            entry => Assert.DoesNotContain(FakeSmtpServer.Password, $"{entry}", StringComparison.Ordinal));
        Assert.All(
            SettingDefinition.All,
            definition => Assert.DoesNotContain("password", definition.Key, StringComparison.OrdinalIgnoreCase));

        await Services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(DatabasePath)!, "secuvara.db*"))
        {
            var content = await File.ReadAllBytesAsync(file, Token);
            Assert.Equal(-1, content.AsSpan().IndexOf(Encoding.UTF8.GetBytes(FakeSmtpServer.Password)));
            Assert.Equal(-1, content.AsSpan().IndexOf("Gizli"u8));
        }
    }

    [Fact]
    public async Task A_password_of_another_machine_has_to_be_entered_again()
    {
        Directory.Delete(Path.Combine(Path.GetDirectoryName(DatabasePath)!, "keys"), recursive: true);
        await RestartAsync();

        Assert.Equal(MailFailureCode.PasswordMissing, await TestAsync());
    }

    [Fact]
    public async Task Nothing_is_tried_before_mail_is_set_up()
    {
        await ConfigureAsync(new() { ["smtp.senderAddress"] = "" });
        await AddRecipientAsync("a@example.com");
        await AttackAsync();
        await RunMailAsync();

        Assert.Equal(0, Assert.Single(await ListAsync()).Attempts);
        Assert.Equal(TestStatus.NotConfigured, (await Get<MailAdministration>().SendTestAsync("a@example.com", "en", Token)).Status);
        Assert.Equal(TestStatus.InvalidAddress, (await Get<MailAdministration>().SendTestAsync("nobody", "en", Token)).Status);
    }

    private async Task<MailFailureCode?> TestAsync() =>
        (await Get<MailAdministration>().SendTestAsync("a@example.com", "en", Token)).Failure?.Code;

    private Task<IReadOnlyList<MailSummary>> ListAsync() => Get<MailAdministration>().ListMailsAsync(Token);
}
