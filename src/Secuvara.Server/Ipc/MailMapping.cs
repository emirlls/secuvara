using System.Diagnostics;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Application.Mail;
using Domain = Secuvara.Domain;
using V1 = Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

/// <summary>Translates messages about mail and its recipients.</summary>
internal static class MailMapping
{
    public static V1.Mail ToMessage(MailSummary mail) => new()
    {
        Address = mail.RecipientAddress,
        Subject = mail.Subject,
        State = mail.State switch
        {
            MailState.Waiting => V1.MailState.Waiting,
            MailState.Sent => V1.MailState.Sent,
            MailState.Failed => V1.MailState.Failed,
            _ => throw new UnreachableException(),
        },
        CreatedAt = mail.CreatedAtUtc.ToTimestamp(),
        Failure = mail.Failure is { } code ? ToMessage(new MailFailure(code, mail.FailureDetail)) : null,
    };

    public static V1.Recipient ToMessage(Domain.Notifications.Recipient recipient) => new()
    {
        Address = recipient.Address,
        Name = recipient.Name,
        Language = recipient.Language,
        ImmediateFrom = recipient.ImmediateFrom is { } severity
            ? MessageMapping.ToMessage(severity)
            : V1.Severity.Unspecified,
        Digest = recipient.Digest switch
        {
            Domain.Notifications.DigestFrequency.Never => V1.DigestFrequency.Never,
            Domain.Notifications.DigestFrequency.Daily => V1.DigestFrequency.Daily,
            Domain.Notifications.DigestFrequency.Weekly => V1.DigestFrequency.Weekly,
            _ => throw new UnreachableException(),
        },
        Detail = recipient.Detail switch
        {
            Domain.Notifications.DetailLevel.Summary => V1.DetailLevel.Summary,
            Domain.Notifications.DetailLevel.Technical => V1.DetailLevel.Technical,
            _ => throw new UnreachableException(),
        },
    };

    public static RecipientValues ToValues(V1.Recipient recipient) => new(
        recipient.Address,
        recipient.Name,
        recipient.Language,
        recipient.ImmediateFrom switch
        {
            V1.Severity.Low => Domain.Detection.Severity.Low,
            V1.Severity.Medium => Domain.Detection.Severity.Medium,
            V1.Severity.High => Domain.Detection.Severity.High,
            V1.Severity.Critical => Domain.Detection.Severity.Critical,
            _ => null,
        },
        recipient.Digest switch
        {
            V1.DigestFrequency.Daily => Domain.Notifications.DigestFrequency.Daily,
            V1.DigestFrequency.Weekly => Domain.Notifications.DigestFrequency.Weekly,
            _ => Domain.Notifications.DigestFrequency.Never,
        },
        ToDetail(recipient.Detail));

    public static Domain.Notifications.DetailLevel ToDetail(V1.DetailLevel detail) => detail == V1.DetailLevel.Summary
        ? Domain.Notifications.DetailLevel.Summary
        : Domain.Notifications.DetailLevel.Technical;

    public static V1.SaveRecipientResult ToMessage(RecipientError error) => error switch
    {
        RecipientError.None => V1.SaveRecipientResult.Saved,
        RecipientError.InvalidAddress => V1.SaveRecipientResult.InvalidAddress,
        RecipientError.Invalid => V1.SaveRecipientResult.Invalid,
        RecipientError.TooMany => V1.SaveRecipientResult.TooMany,
        _ => throw new UnreachableException(),
    };

    public static V1.SendTestMailReply ToMessage(TestResult result) => new()
    {
        Result = result.Status switch
        {
            TestStatus.Sent => V1.TestMailResult.Sent,
            TestStatus.InvalidAddress => V1.TestMailResult.InvalidAddress,
            TestStatus.NotConfigured => V1.TestMailResult.NotConfigured,
            TestStatus.Failed => V1.TestMailResult.Failed,
            _ => throw new UnreachableException(),
        },
        Failure = result.Failure is { } failure ? ToMessage(failure) : null,
    };

    private static V1.MailFailure ToMessage(MailFailure failure) => new()
    {
        Code = failure.Code switch
        {
            MailFailureCode.PasswordMissing => V1.MailFailureCode.PasswordMissing,
            MailFailureCode.PasswordNeedsEncryption => V1.MailFailureCode.PasswordNeedsEncryption,
            MailFailureCode.Unreachable => V1.MailFailureCode.Unreachable,
            MailFailureCode.CertificateRefused => V1.MailFailureCode.CertificateRefused,
            MailFailureCode.EncryptionUnavailable => V1.MailFailureCode.EncryptionUnavailable,
            MailFailureCode.SignInRefused => V1.MailFailureCode.SignInRefused,
            MailFailureCode.SenderRefused => V1.MailFailureCode.SenderRefused,
            MailFailureCode.RecipientRefused => V1.MailFailureCode.RecipientRefused,
            MailFailureCode.MessageRefused => V1.MailFailureCode.MessageRefused,
            MailFailureCode.Demo => V1.MailFailureCode.Demo,
            _ => throw new UnreachableException(),
        },
        Detail = failure.Detail ?? string.Empty,
    };
}
