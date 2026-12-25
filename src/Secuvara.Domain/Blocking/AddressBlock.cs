namespace Secuvara.Domain.Blocking;

/// <summary>Somebody decided that the machines refuse everything from an address for a while.</summary>
public sealed record AddressBlock
{
    /// <summary>Identifies the block. In its usual form, so that it is not blocked twice.</summary>
    public required string Address { get; init; }

    /// <summary>The incident that was the reason, if there was one. It may have been deleted since.</summary>
    public long? IncidentId { get; init; }

    public required string CreatedBy { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>Every block ends by itself, because addresses change hands.</summary>
    public required DateTimeOffset ExpiresAtUtc { get; init; }

    public bool IsActiveAt(DateTimeOffset time) => time < ExpiresAtUtc;
}
