using Secuvara.Domain.Notifications;

namespace Secuvara.Domain.Detection;

/// <summary>
/// A public list of addresses that attacked others before. The whole list is downloaded, so that
/// nobody outside learns which addresses are looked up in it.
/// </summary>
public sealed record ThreatList
{
    /// <summary>These lists change slowly, and their owners block those who ask too often.</summary>
    private static readonly TimeSpan s_interval = TimeSpan.FromDays(1);

    /// <summary>Identifies the list.</summary>
    public required string Name { get; init; }

    public required string Address { get; init; }

    /// <summary>How many addresses and networks the stored copy contains.</summary>
    public int Entries { get; init; }

    /// <summary>When the stored copy was downloaded, or null when there is none.</summary>
    public DateTimeOffset? UpdatedAtUtc { get; init; }

    /// <summary>How many attempts failed since the last one that worked.</summary>
    public int Attempts { get; init; }

    public DateTimeOffset NextAttemptAtUtc { get; init; }

    /// <summary>Why the last attempt failed, or null when it did not. The stored copy stays in use.</summary>
    public ThreatListFailureCode? Failure { get; init; }

    public string? FailureDetail { get; init; }

    public ThreatList Updated(int entries, DateTimeOffset now) => this with
    {
        Entries = entries,
        UpdatedAtUtc = now,
        Attempts = 0,
        NextAttemptAtUtc = now + s_interval,
        Failure = null,
        FailureDetail = null,
    };

    public ThreatList Failed(ThreatListFailureCode failure, string? detail, DateTimeOffset now) => this with
    {
        Attempts = Attempts + 1,
        NextAttemptAtUtc = now + RetryDelay.After(Attempts + 1),
        Failure = failure,
        FailureDetail = detail,
    };
}

// Stored, so do not renumber.
public enum ThreatListFailureCode
{
    Unreachable = 1,
    CertificateRefused = 2,
    Refused = 3,
    TooLarge = 4,

    /// <summary>The answer does not contain addresses, for example because it is a page to sign in.</summary>
    NotAList = 5,
}
