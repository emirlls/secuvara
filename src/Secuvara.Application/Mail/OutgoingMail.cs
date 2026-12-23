namespace Secuvara.Application.Mail;

/// <summary>A mail in the queue, and later in the history.</summary>
public sealed class OutgoingMail
{
    private const int MaxAttempts = 48;

    private static readonly TimeSpan[] s_delays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1),
    ];

    private OutgoingMail()
    {
    }

    public Guid Id { get; private set; }

    public string RecipientAddress { get; private set; } = null!;

    public string RecipientName { get; private set; } = null!;

    public MailKind Kind { get; private set; }

    public string Subject { get; private set; } = null!;

    public string Html { get; private set; } = null!;

    public string Text { get; private set; } = null!;

    public MailState State { get; private set; }

    public int Attempts { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset NextAttemptAtUtc { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    /// <summary>Why the last attempt failed.</summary>
    public MailFailureCode? Failure { get; private set; }

    public string? FailureDetail { get; private set; }

    public static OutgoingMail Create(
        string address, string name, MailKind kind, MailContent content, DateTimeOffset now) => new()
        {
            Id = Guid.CreateVersion7(),
            RecipientAddress = address,
            RecipientName = name,
            Kind = kind,
            Subject = content.Subject,
            Html = content.Html,
            Text = content.Text,
            State = MailState.Waiting,
            CreatedAtUtc = now,
            NextAttemptAtUtc = now,
        };

    public void MarkSent(DateTimeOffset now)
    {
        Attempts++;
        State = MailState.Sent;
        SentAtUtc = now;
        Failure = null;
        FailureDetail = null;

        // The history only needs to show that there was a mail.
        Html = string.Empty;
        Text = string.Empty;
    }

    public void MarkFailed(MailFailure failure, DateTimeOffset now)
    {
        Attempts++;
        Failure = failure.Code;
        FailureDetail = failure.Detail;

        if (failure.IsPermanent || Attempts >= MaxAttempts)
        {
            State = MailState.Failed;
        }
        else
        {
            NextAttemptAtUtc = now + s_delays[Math.Min(Attempts, s_delays.Length) - 1];
        }
    }
}

public sealed record MailContent(string Subject, string Html, string Text);

// Stored, so do not renumber.
public enum MailKind
{
    Notice = 1,
    Digest = 2,
}

// Stored, so do not renumber.
public enum MailState
{
    Waiting = 1,
    Sent = 2,
    Failed = 3,
}
