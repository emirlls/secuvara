namespace Secuvara.Domain.Events;

/// <summary>Something that happened on a watched machine, in the same shape for every source.</summary>
public sealed record SecurityEvent
{
    public required Guid Id { get; init; }

    public required string Type { get; init; }

    public required DateTimeOffset OccurredAtUtc { get; init; }

    public required DateTimeOffset ObservedAtUtc { get; init; }

    /// <summary>The log the event was read from.</summary>
    public required string Source { get; init; }

    /// <summary>Identifies the record within <see cref="Source"/>.</summary>
    public required string SourceRef { get; init; }

    public required string Host { get; init; }

    public string? SourceIp { get; init; }

    /// <summary>The account name as it was typed. Attackers choose this text.</summary>
    public string? User { get; init; }

    /// <summary>What was aimed at, such as the path of a web request.</summary>
    public string? Target { get; init; }

    public string? Excerpt { get; init; }
}
