using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Application.Users;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Incidents;

/// <summary>Records what people decide about incidents.</summary>
public sealed class IncidentHandling(
    IIncidentActivityStore store,
    IUserAccounts accounts,
    EventIngestion ingestion,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    public const int MaxNoteLength = 4000;

    /// <summary>Returns the names of the users who can take care of an incident.</summary>
    public async Task<IReadOnlyList<string>> ListAssigneesAsync(CancellationToken cancellationToken) =>
    [
        .. (await accounts.ListAsync(cancellationToken)).Where(CanHandle)
            .Select(account => account.Name)
            .Order(StringComparer.OrdinalIgnoreCase),
    ];

    public async Task<HandlingResult> AddAsync(
        Actor actor, long incidentId, IncidentDecision decision, CancellationToken cancellationToken)
    {
        var note = string.IsNullOrWhiteSpace(decision.Note) ? null : decision.Note.Trim();
        var assignee = decision.Assignee;

        if ((decision.Status is null && note is null && assignee is null) || note?.Length > MaxNoteLength)
        {
            return HandlingResult.Invalid;
        }

        if (!string.IsNullOrEmpty(assignee))
        {
            if (await accounts.FindByNameAsync(assignee) is not { } account || !CanHandle(account))
            {
                return HandlingResult.Invalid;
            }

            // Names are found without regard to case, but compared with it later.
            assignee = account.Name;
        }

        var saved = await store.TryAddAsync(
            new IncidentActivity
            {
                IncidentId = incidentId,
                AtUtc = timeProvider.GetUtcNow(),
                Author = actor.Name,
                Status = decision.Status,
                Assignee = assignee,
                Note = note,
            },
            cancellationToken);

        return saved ? HandlingResult.Saved : HandlingResult.NotFound;
    }

    /// <summary>Returns the ID of the new incident, or null when the alert cannot be separated.</summary>
    public async Task<long?> SeparateAsync(
        Actor actor, long incidentId, Guid alertId, CancellationToken cancellationToken)
    {
        if (await ingestion.SeparateAsync(incidentId, alertId, cancellationToken) is not { } separated)
        {
            return null;
        }

        await auditLog.WriteAsync(
            AuditEntry.Create(
                timeProvider.GetUtcNow(), actor, AuditActions.IncidentSeparated, $"#{incidentId}", after: $"#{separated}"),
            cancellationToken);
        return separated;
    }

    private static bool CanHandle(UserAccount account) =>
        account.IsEnabled && RolePermissions.Allows(account.Role, Permission.HandleIncidents);
}

/// <param name="Status">The new status, or null to keep it.</param>
/// <param name="Note">What to remember, or null for nothing.</param>
/// <param name="Assignee">Who takes care of the incident from now on, empty for nobody, or null to keep it.</param>
public sealed record IncidentDecision(IncidentStatus? Status = null, string? Note = null, string? Assignee = null);

public enum HandlingResult
{
    Saved,
    Invalid,
    NotFound,
}

public interface IIncidentActivityStore
{
    /// <summary>
    /// Saves the activity and applies its status and assignee to the incident. Returns false when
    /// there is no such incident.
    /// </summary>
    Task<bool> TryAddAsync(IncidentActivity activity, CancellationToken cancellationToken);
}
