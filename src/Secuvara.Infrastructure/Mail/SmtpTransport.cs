using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Secuvara.Application.Mail;
using IMailTransport = Secuvara.Application.Mail.IMailTransport;

namespace Secuvara.Infrastructure.Mail;

internal sealed class SmtpTransport : IMailTransport
{
    private const int MaxDetailLength = 200;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    public async Task<MailFailure?> SendAsync(MailServer server, OutgoingMail mail, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_timeout);

        using var client = new SmtpClient
        {
            ServerCertificateValidationCallback = (_, certificate, chain, errors) =>
                IsTrusted(certificate, chain, errors, server.CertificateAuthority),

            // Needs access to the internet, which servers often do not have.
            CheckCertificateRevocation = false,
        };

        try
        {
            if (await ConnectAsync(client, server, timeout.Token) is { } failure)
            {
                return failure;
            }

            using var message = CreateMessage(server, mail);
            await client.SendAsync(message, timeout.Token);
        }
        catch (SmtpCommandException exception)
        {
            return ToFailure(exception);
        }
        catch (Exception exception) when (IsConnectionProblem(exception) && !cancellationToken.IsCancellationRequested)
        {
            return new MailFailure(MailFailureCode.Unreachable);
        }

        // The server has the mail now. Failing to say goodbye must not send it again.
        try
        {
            await client.DisconnectAsync(quit: true, timeout.Token);
        }
        catch (Exception exception) when (exception is SmtpCommandException || IsConnectionProblem(exception))
        {
        }

        return null;
    }

    private static async Task<MailFailure?> ConnectAsync(
        SmtpClient client, MailServer server, CancellationToken cancellationToken)
    {
        try
        {
            await client.ConnectAsync(
                server.Host,
                server.Port,
                server.Security switch
                {
                    MailSecurity.Tls => SecureSocketOptions.SslOnConnect,
                    MailSecurity.None => SecureSocketOptions.None,

                    // Unlike "when available", this does not let anybody on the way turn encryption off.
                    _ => SecureSocketOptions.StartTls,
                },
                cancellationToken);
        }
        catch (SslHandshakeException)
        {
            return new MailFailure(MailFailureCode.CertificateRefused);
        }
        catch (NotSupportedException)
        {
            return new MailFailure(MailFailureCode.EncryptionUnavailable);
        }
        catch (SmtpCommandException)
        {
            return new MailFailure(MailFailureCode.Unreachable);
        }

        if (server.SignIn is null)
        {
            return null;
        }

        // What the server says here is not passed on, because it could repeat the password.
        try
        {
            await client.AuthenticateAsync(server.SignIn.User, server.SignIn.Password, cancellationToken);
            return null;
        }
        catch (Exception exception) when (exception is AuthenticationException or NotSupportedException or SmtpCommandException)
        {
            return new MailFailure(MailFailureCode.SignInRefused);
        }
    }

    private static MimeMessage CreateMessage(MailServer server, OutgoingMail mail)
    {
        var message = new MimeMessage
        {
            Subject = mail.Subject,
            Date = mail.CreatedAtUtc,

            // Stays the same when a mail is sent again, so that mail servers can notice it.
            MessageId = $"{mail.Id:N}@{server.SenderAddress.Split('@')[^1]}",
            Body = new BodyBuilder { HtmlBody = mail.Html, TextBody = mail.Text }.ToMessageBody(),
        };

        message.From.Add(new MailboxAddress(server.SenderName, server.SenderAddress));
        message.To.Add(new MailboxAddress(mail.RecipientName, mail.RecipientAddress));

        // Keeps out-of-office replies away (RFC 3834).
        message.Headers.Add("Auto-Submitted", "auto-generated");
        return message;
    }

    private static bool IsTrusted(
        X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors, byte[]? authority)
    {
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        // An own authority can only replace an unknown one. The name must still be right.
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || authority is null || certificate is null)
        {
            return false;
        }

        using var trusted = X509CertificateLoader.LoadCertificate(authority);
        using var presented = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        using var own = new X509Chain();
        own.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        own.ChainPolicy.CustomTrustStore.Add(trusted);
        own.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        own.ChainPolicy.DisableCertificateDownloads = true;
        own.ChainPolicy.ApplicationPolicy.Add(new("1.3.6.1.5.5.7.3.1"));

        if (chain is not null)
        {
            own.ChainPolicy.ExtraStore.AddRange(chain.ChainElements.Select(element => element.Certificate).ToArray());
        }

        return own.Build(presented);
    }

    private static MailFailure ToFailure(SmtpCommandException exception)
    {
        var isPermanent = (int)exception.StatusCode >= 500;
        var text = exception.Message.ReplaceLineEndings(" ");
        var detail = $"{(int)exception.StatusCode} {new string([.. text.Where(c => !char.IsControl(c)).Take(MaxDetailLength)])}";

        return exception.ErrorCode switch
        {
            SmtpErrorCode.SenderNotAccepted => new MailFailure(MailFailureCode.SenderRefused, detail),
            SmtpErrorCode.RecipientNotAccepted => new MailFailure(MailFailureCode.RecipientRefused, detail, isPermanent),
            _ => new MailFailure(MailFailureCode.MessageRefused, detail, isPermanent),
        };
    }

    private static bool IsConnectionProblem(Exception exception) => exception
        is SocketException or IOException or OperationCanceledException or TimeoutException or ProtocolException
        or ServiceNotConnectedException;
}
