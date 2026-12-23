using Secuvara.Application.Access;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Incidents;

/// <summary>Records what people decide about incidents.</summary>
public sealed class IncidentHandling(IIncidentActivityStore store, TimeProvider timeProvider)
{
    public const int MaxNoteLength = 4000;

    public async Task<HandlingResult> AddAsync(
        Actor actor, long incidentId, IncidentStatus? status, string? note, CancellationToken cancellationToken)
    {
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        if ((status is null && note is null) || note?.Length > MaxNoteLength)
        {
            return HandlingResult.Invalid;
        }

        var saved = await store.TryAddAsync(
            new IncidentActivity
            {
                IncidentId = incidentId,
                AtUtc = timeProvider.GetUtcNow(),
                Author = actor.Name,
                Status = status,
                Note = note,
            },
            cancellationToken);

        return saved ? HandlingResult.Saved : HandlingResult.NotFound;
    }
}

public enum HandlingResult
{
    Saved,
    Invalid,
    NotFound,
}

public interface IIncidentActivityStore
{
    /// <summary>
    /// Saves the activity and applies its status to the incident. Returns false when there is no
    /// such incident.
    /// </summary>
    Task<bool> TryAddAsync(IncidentActivity activity, CancellationToken cancellationToken);
}
