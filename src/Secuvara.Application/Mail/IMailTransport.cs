namespace Secuvara.Application.Mail;

public interface IMailTransport
{
    /// <summary>Hands a mail to the server. Returns null when the server accepted it.</summary>
    Task<MailFailure?> SendAsync(MailServer server, OutgoingMail mail, CancellationToken cancellationToken);
}

/// <param name="Host">The name of the server, which its certificate must contain.</param>
/// <param name="Port">The port, usually 587 or 465.</param>
/// <param name="Security">How the connection is protected.</param>
/// <param name="CertificateAuthority">A certificate to trust as well, or null.</param>
/// <param name="SignIn">Null when the server does not ask for it.</param>
/// <param name="SenderAddress">The address that mails come from.</param>
/// <param name="SenderName">The name that mails come from.</param>
public sealed record MailServer(
    string Host,
    int Port,
    MailSecurity Security,
    byte[]? CertificateAuthority,
    MailSignIn? SignIn,
    string SenderAddress,
    string SenderName);

/// <summary>Not a record, because those write all their values into logs and messages.</summary>
public sealed class MailSignIn(string user, string password)
{
    public string User { get; } = user;

    public string Password { get; } = password;
}

public enum MailSecurity
{
    /// <summary>Starts readable, but refuses to go on without encryption.</summary>
    StartTls,
    Tls,
    None,
}
