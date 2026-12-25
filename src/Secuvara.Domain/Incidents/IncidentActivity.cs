namespace Secuvara.Domain.Incidents;

/// <summary>A note or a decision of a person about an incident.</summary>
public sealed record IncidentActivity
{
    public long Id { get; init; }

    public required long IncidentId { get; init; }

    public required DateTimeOffset AtUtc { get; init; }

    public required string Author { get; init; }

    /// <summary>The new status, or null when it stayed the same.</summary>
    public IncidentStatus? Status { get; init; }

    /// <summary>Who takes care of the incident now, empty for nobody, or null when that stayed the same.</summary>
    public string? Assignee { get; init; }

    public string? Note { get; init; }
}
