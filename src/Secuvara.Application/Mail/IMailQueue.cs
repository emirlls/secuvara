using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Mail;

/// <summary>Remembers what must be sent, so that a restart loses nothing.</summary>
public interface IMailQueue
{
    /// <summary>Returns the incidents that recipients have not heard about yet, oldest first.</summary>
    Task<IReadOnlyList<PendingNotice>> ListNoticesAsync(CancellationToken cancellationToken);

    /// <summary>Counts mails about incidents to a recipient that were created since.</summary>
    Task<int> CountNoticeMailsAsync(string address, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Replaces notices with mails, unless the recipient was removed in the meantime.</summary>
    Task AddNoticeMailsAsync(
        string address,
        IReadOnlyCollection<PendingNotice> handled,
        IReadOnlyCollection<OutgoingMail> mails,
        CancellationToken cancellationToken);

    /// <summary>Adds a digest and records what it covers, unless the recipient was removed in the meantime.</summary>
    Task AddDigestAsync(OutgoingMail mail, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Returns the mails to send now, oldest first.</summary>
    Task<IReadOnlyList<OutgoingMail>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveAttemptAsync(OutgoingMail mail, CancellationToken cancellationToken);

    /// <summary>Makes all mails due that wait because of a problem with the server.</summary>
    Task ResumeAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Tries a mail again now. Returns false when there is no such mail that was not sent.</summary>
    Task<bool> RetryAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Returns the newest mails first, without their content.</summary>
    Task<IReadOnlyList<MailSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    Task<MailCounts> CountAsync(CancellationToken cancellationToken);
}

/// <summary>An incident that a recipient must hear about.</summary>
public sealed record PendingNotice
{
    public long Id { get; init; }

    public required string RecipientAddress { get; init; }

    public required long IncidentId { get; init; }
}

public sealed record MailSummary(
    Guid Id,
    string RecipientAddress,
    MailKind Kind,
    string Subject,
    MailState State,
    int Attempts,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset NextAttemptAtUtc,
    DateTimeOffset? SentAtUtc,
    MailFailureCode? Failure,
    string? FailureDetail);

/// <param name="Waiting">Mails that will be tried, or tried again.</param>
/// <param name="Delayed">Those of them that failed before.</param>
/// <param name="Failed">Mails that were given up.</param>
public sealed record MailCounts(int Waiting, int Delayed, int Failed);
