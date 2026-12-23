using Secuvara.Domain.Detection;

namespace Secuvara.Domain.Notifications;

/// <summary>Somebody who receives mail, and what they want to know.</summary>
public sealed record Recipient
{
    /// <summary>In lower case. Identifies the recipient.</summary>
    public required string Address { get; init; }

    public required string Name { get; init; }

    public required string Language { get; init; }

    /// <summary>The least serious incidents to hear about at once, or null for none.</summary>
    public required Severity? ImmediateFrom { get; init; }

    public required DigestFrequency Digest { get; init; }

    public required DetailLevel Detail { get; init; }

    /// <summary>The end of what digests have covered so far.</summary>
    public required DateTimeOffset DigestedUntilUtc { get; init; }

    /// <summary>
    /// Decides whether to tell the recipient at once. More alerts in an incident they know about are
    /// not worth another mail, unless it becomes critical.
    /// </summary>
    /// <param name="severity">How serious the incident is now.</param>
    /// <param name="before">How serious it was before, or null when it was opened or opened again.</param>
    public bool WantsNotice(Severity severity, Severity? before) =>
        severity >= ImmediateFrom
        && (before is null || before < ImmediateFrom || (severity == Severity.Critical && before < Severity.Critical));
}

// Stored, so do not renumber.
public enum DigestFrequency
{
    Never = 0,
    Daily = 1,
    Weekly = 2,
}

// Stored, so do not renumber.
public enum DetailLevel
{
    /// <summary>What happened and what to do, for people who do not run the server.</summary>
    Summary = 1,

    /// <summary>Also addresses, machines and rules.</summary>
    Technical = 2,
}
