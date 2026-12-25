using System.Diagnostics;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Application.Webhooks;
using Domain = Secuvara.Domain;
using V1 = Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

/// <summary>Translates messages about webhooks.</summary>
internal static class WebhookMapping
{
    public static V1.Webhook ToMessage(Domain.Notifications.Webhook webhook) => new()
    {
        Name = webhook.Name,
        Kind = webhook.Kind switch
        {
            Domain.Notifications.WebhookKind.Slack => V1.WebhookKind.Slack,
            Domain.Notifications.WebhookKind.Teams => V1.WebhookKind.Teams,
            Domain.Notifications.WebhookKind.Discord => V1.WebhookKind.Discord,
            Domain.Notifications.WebhookKind.Generic => V1.WebhookKind.Generic,
            _ => throw new UnreachableException(),
        },
        Host = webhook.Host,
        Language = webhook.Language,
        ImmediateFrom = MessageMapping.ToMessage(webhook.ImmediateFrom),
        Detail = webhook.Detail == Domain.Notifications.DetailLevel.Summary ? V1.DetailLevel.Summary : V1.DetailLevel.Technical,
        LastSentAt = webhook.LastSentAtUtc?.ToTimestamp(),
        Failure = webhook.Failure is { } code ? ToMessage(new WebhookFailure(code, webhook.FailureDetail)) : null,
    };

    /// <summary>What is not specified becomes a value that is refused.</summary>
    public static WebhookValues ToValues(V1.Webhook webhook, string address) => new(
        webhook.Name,
        webhook.Kind switch
        {
            V1.WebhookKind.Slack => Domain.Notifications.WebhookKind.Slack,
            V1.WebhookKind.Teams => Domain.Notifications.WebhookKind.Teams,
            V1.WebhookKind.Discord => Domain.Notifications.WebhookKind.Discord,
            V1.WebhookKind.Generic => Domain.Notifications.WebhookKind.Generic,
            _ => default,
        },
        address,
        webhook.Language,
        webhook.ImmediateFrom switch
        {
            V1.Severity.Low => Domain.Detection.Severity.Low,
            V1.Severity.Medium => Domain.Detection.Severity.Medium,
            V1.Severity.High => Domain.Detection.Severity.High,
            _ => Domain.Detection.Severity.Critical,
        },
        MailMapping.ToDetail(webhook.Detail));

    public static V1.SaveWebhookResult ToMessage(WebhookError error) => error switch
    {
        WebhookError.None => V1.SaveWebhookResult.Saved,
        WebhookError.InvalidName => V1.SaveWebhookResult.InvalidName,
        WebhookError.InvalidAddress => V1.SaveWebhookResult.InvalidAddress,
        WebhookError.Invalid => V1.SaveWebhookResult.Invalid,
        WebhookError.TooMany => V1.SaveWebhookResult.TooMany,
        _ => throw new UnreachableException(),
    };

    public static V1.SendTestWebhookReply ToMessage(WebhookTestResult result) =>
        new() { Failure = result.Failure is { } failure ? ToMessage(failure) : null };

    private static V1.WebhookFailure ToMessage(WebhookFailure failure) => new()
    {
        Code = failure.Code switch
        {
            Domain.Notifications.WebhookFailureCode.AddressMissing => V1.WebhookFailureCode.AddressMissing,
            Domain.Notifications.WebhookFailureCode.Unreachable => V1.WebhookFailureCode.Unreachable,
            Domain.Notifications.WebhookFailureCode.CertificateRefused => V1.WebhookFailureCode.CertificateRefused,
            Domain.Notifications.WebhookFailureCode.Refused => V1.WebhookFailureCode.Refused,
            Domain.Notifications.WebhookFailureCode.Demo => V1.WebhookFailureCode.Demo,
            _ => throw new UnreachableException(),
        },
        Detail = failure.Detail ?? string.Empty,
    };
}
