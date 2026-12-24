using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>The mail server, the queue and the recipients as text for people.</summary>
internal static class MailText
{
    private const int ShownMails = 10;

    public static string DescribeStatus(GetMailReply reply)
    {
        var facts = Layout.Table([
            [Text.MailServer, reply.IsConfigured ? Text.MailConfigured : Text.MailNotConfigured],
            [Text.MailPassword, reply.HasPassword ? Text.MailPasswordStored : Text.MailPasswordNone],
            [Text.MailEncryption, reply.IsEncrypted ? Text.Enabled : Text.Disabled],
            [Text.MailWaiting, $"{reply.Waiting}"],
            [Text.MailFailed, $"{reply.Failed}"],
        ]);

        return reply.Mails.Count == 0 ? facts : string.Join(Environment.NewLine, [
            facts,
            string.Empty,
            Layout.Table([
                [Text.MailCreated, Text.Recipient, Text.State, Text.MailSubject],
                .. reply.Mails.Take(ShownMails).Select(mail => new[]
                {
                    LocalTime.Format(mail.CreatedAt),
                    mail.Address,
                    Describe(mail),
                    mail.Subject,
                }),
            ]),
        ]);
    }

    public static string DescribeRecipients(GetMailReply reply) => reply.Recipients.Count == 0
        ? Text.NoRecipients
        : Layout.Table([
            [Text.Address, Text.RecipientName, Text.LanguageTitle, Text.Immediate, Text.Digest, Text.Detail],
            .. reply.Recipients.Select(recipient => new[]
            {
                recipient.Address,
                recipient.Name,
                recipient.Language,
                recipient.ImmediateFrom == Severity.Unspecified ? Text.Never : IncidentText.Describe(recipient.ImmediateFrom),
                recipient.Digest switch
                {
                    DigestFrequency.Daily => Text.Daily,
                    DigestFrequency.Weekly => Text.Weekly,
                    _ => Text.Never,
                },
                recipient.Detail == DetailLevel.Summary ? Text.DetailSummary : Text.DetailTechnical,
            }),
        ]);

    public static string Describe(MailFailure failure)
    {
        var reason = failure.Code switch
        {
            MailFailureCode.PasswordMissing => Text.FailurePasswordMissing,
            MailFailureCode.PasswordNeedsEncryption => Text.FailurePasswordNeedsEncryption,
            MailFailureCode.Unreachable => Text.FailureUnreachable,
            MailFailureCode.CertificateRefused => Text.FailureCertificateRefused,
            MailFailureCode.EncryptionUnavailable => Text.FailureEncryptionUnavailable,
            MailFailureCode.SignInRefused => Text.FailureSignInRefused,
            MailFailureCode.SenderRefused => Text.FailureSenderRefused,
            MailFailureCode.RecipientRefused => Text.FailureRecipientRefused,
            MailFailureCode.MessageRefused => Text.FailureMessageRefused,
            MailFailureCode.Demo => Text.FailureDemo,
            _ => Text.Unknown,
        };

        return failure.Detail.Length == 0 ? reason : $"{reason} ({failure.Detail})";
    }

    private static string Describe(Mail mail)
    {
        var state = mail.State switch
        {
            MailState.Waiting => Text.MailWaiting,
            MailState.Sent => Text.MailSent,
            MailState.Failed => Text.MailFailed,
            _ => Text.Unknown,
        };

        return mail.Failure is null ? state : $"{state}: {Describe(mail.Failure)}";
    }
}
