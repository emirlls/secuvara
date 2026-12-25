using Secuvara.Domain.Detection;

namespace Secuvara.Domain.Notifications;

/// <summary>
/// A channel of a chat, or a program, that hears about incidents at once. Its address is kept
/// apart, because whoever knows it can write to the channel.
/// </summary>
public sealed record Webhook
{
    /// <summary>Identifies the webhook.</summary>
    public required string Name { get; init; }

    public required WebhookKind Kind { get; init; }

    /// <summary>The part of the address that is not secret.</summary>
    public required string Host { get; init; }

    public required string Language { get; init; }

    /// <summary>The least serious incidents to report.</summary>
    public required Severity ImmediateFrom { get; init; }

    public required DetailLevel Detail { get; init; }

    /// <summary>How many attempts failed since the last one that worked.</summary>
    public int Attempts { get; init; }

    public DateTimeOffset NextAttemptAtUtc { get; init; }

    public DateTimeOffset? LastSentAtUtc { get; init; }

    /// <summary>Why the last attempt failed, or null when it did not.</summary>
    public WebhookFailureCode? Failure { get; init; }

    public string? FailureDetail { get; init; }

    /// <inheritdoc cref="NoticePolicy.IsWorthNotice"/>
    public bool WantsNotice(Severity severity, Severity? before) =>
        NoticePolicy.IsWorthNotice(ImmediateFrom, severity, before);

    public Webhook Sent(DateTimeOffset now) =>
        this with { Attempts = 0, NextAttemptAtUtc = now, LastSentAtUtc = now, Failure = null, FailureDetail = null };

    public Webhook Failed(WebhookFailureCode failure, string? detail, DateTimeOffset now) => this with
    {
        Attempts = Attempts + 1,
        NextAttemptAtUtc = now + RetryDelay.After(Attempts + 1),
        Failure = failure,
        FailureDetail = detail,
    };
}

// Stored, so do not renumber.
public enum WebhookKind
{
    /// <summary>Also understood by Mattermost and Rocket.Chat.</summary>
    Slack = 1,
    Teams = 2,
    Discord = 3,

    /// <summary>Plain values, for programs.</summary>
    Generic = 4,
}

// Stored, so do not renumber.
public enum WebhookFailureCode
{
    /// <summary>The address was encrypted on another machine.</summary>
    AddressMissing = 1,
    Unreachable = 2,
    CertificateRefused = 3,
    Refused = 4,

    /// <summary>The demo never sends anything.</summary>
    Demo = 5,
}
