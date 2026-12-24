namespace Secuvara.Domain.Detection;

/// <summary>
/// What one rule leaves out, because somebody knows that it is harmless. Everything that is given
/// has to match, so that an exception can be as narrow as its reason.
/// </summary>
public sealed record RuleException
{
    /// <summary>At the end of a target, stands for any text.</summary>
    public const char Wildcard = '*';

    public required int Id { get; init; }

    public required string RuleId { get; init; }

    /// <summary>A network such as 10.0.0.0/24, or null for any source.</summary>
    public string? Source { get; init; }

    /// <summary>An account. Without a domain it stands for the account in every domain.</summary>
    public string? User { get; init; }

    /// <summary>A path, a file or whatever else was aimed at. May end with a <see cref="Wildcard"/>.</summary>
    public string? Target { get; init; }

    public required string Reason { get; init; }

    public required string CreatedBy { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>Null when it does not end by itself.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; init; }

    public bool IsActiveAt(DateTimeOffset time) => ExpiresAtUtc is null || time < ExpiresAtUtc;
}
