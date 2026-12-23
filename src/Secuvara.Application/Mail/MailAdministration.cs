using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;

namespace Secuvara.Application.Mail;

/// <summary>Sets up and checks the mail server, for the command line and the web panel alike.</summary>
public sealed class MailAdministration(
    ISettingsStore settings,
    IMailPasswordStore passwords,
    IMailQueue queue,
    IMailTransport transport,
    TimeProvider timeProvider)
{
    private const int MaxPasswordLength = 512;
    private const int MaxHistory = 50;

    public async Task<MailStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;
        var password = await passwords.FindAsync(cancellationToken);

        return new MailStatus(
            IsConfigured(values),
            password?.IsFor(values.SmtpHost) == true,
            values.SmtpSecurity != SettingDefinition.Unencrypted,
            await queue.CountAsync(cancellationToken));
    }

    public Task<IReadOnlyList<MailSummary>> ListMailsAsync(CancellationToken cancellationToken) =>
        queue.ListAsync(MaxHistory, cancellationToken);

    /// <summary>Returns false when the password is not valid or there is no mail server to keep it for.</summary>
    public async Task<bool> SetPasswordAsync(Actor actor, string password, CancellationToken cancellationToken)
    {
        var host = (await settings.GetAsync(cancellationToken)).Values.SmtpHost;

        if (host.Length == 0 || password.Length is 0 or > MaxPasswordLength || password.Any(char.IsControl))
        {
            return false;
        }

        await passwords.SaveAsync(
            new MailPassword(host, password), CreateEntry(actor, AuditActions.MailPasswordChanged, host), cancellationToken);
        return true;
    }

    public async Task RemovePasswordAsync(Actor actor, CancellationToken cancellationToken)
    {
        if (await passwords.FindAsync(cancellationToken) is { } password)
        {
            await passwords.RemoveAsync(
                CreateEntry(actor, AuditActions.MailPasswordRemoved, password.Host), cancellationToken);
        }
    }

    /// <summary>Sends a mail now and says how it went.</summary>
    public async Task<TestResult> SendTestAsync(string address, string language, CancellationToken cancellationToken)
    {
        if (MailAddresses.Parse(address) is not { } to)
        {
            return new TestResult(TestStatus.InvalidAddress);
        }

        var (server, failure) = await FindServerAsync(cancellationToken);

        if (server is null && failure is null)
        {
            return new TestResult(TestStatus.NotConfigured);
        }

        var now = timeProvider.GetUtcNow();
        failure ??= await transport.SendAsync(
            server!,
            OutgoingMail.Create(to, string.Empty, MailKind.Notice, MailWriter.WriteTest(language), now),
            cancellationToken);

        if (failure is not null)
        {
            return new TestResult(TestStatus.Failed, failure);
        }

        await queue.ResumeAsync(now, cancellationToken);
        return new TestResult(TestStatus.Sent);
    }

    public Task<bool> RetryAsync(Guid id, CancellationToken cancellationToken) =>
        queue.RetryAsync(id, timeProvider.GetUtcNow(), cancellationToken);

    /// <summary>
    /// Returns the server to use, or what keeps it from being used, or neither when nobody has set
    /// one up.
    /// </summary>
    internal async Task<(MailServer? Server, MailFailure? Failure)> FindServerAsync(CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;

        if (!IsConfigured(values))
        {
            return (null, null);
        }

        MailSignIn? signIn = null;

        if (values.SmtpUser.Length > 0)
        {
            if (values.SmtpSecurity == SettingDefinition.Unencrypted)
            {
                return (null, new MailFailure(MailFailureCode.PasswordNeedsEncryption));
            }

            if (await passwords.FindAsync(cancellationToken) is not { } password || !password.IsFor(values.SmtpHost))
            {
                return (null, new MailFailure(MailFailureCode.PasswordMissing));
            }

            signIn = new MailSignIn(values.SmtpUser, password.Value);
        }

        return (
            new MailServer(
                values.SmtpHost,
                values.SmtpPort,
                values.SmtpSecurity switch
                {
                    "tls" => MailSecurity.Tls,
                    SettingDefinition.Unencrypted => MailSecurity.None,
                    _ => MailSecurity.StartTls,
                },
                values.SmtpCertificateAuthority.Length == 0 ? null : Convert.FromBase64String(values.SmtpCertificateAuthority),
                signIn,
                values.SmtpSenderAddress,
                values.SmtpSenderName),
            null);
    }

    private static bool IsConfigured(PanelSettings values) =>
        values.SmtpHost.Length > 0 && values.SmtpSenderAddress.Length > 0;

    private AuditEntry CreateEntry(Actor actor, string action, string host) =>
        AuditEntry.Create(timeProvider.GetUtcNow(), actor, action, host);
}

/// <param name="IsConfigured">Whether there is a server and a sender. Otherwise nothing is sent.</param>
/// <param name="HasPassword">Whether there is a password for the current server.</param>
/// <param name="IsEncrypted">Whether others on the network cannot read the mails.</param>
/// <param name="Counts">What is in the queue.</param>
public sealed record MailStatus(bool IsConfigured, bool HasPassword, bool IsEncrypted, MailCounts Counts);

public sealed record TestResult(TestStatus Status, MailFailure? Failure = null);

public enum TestStatus
{
    Sent,
    InvalidAddress,
    NotConfigured,
    Failed,
}
