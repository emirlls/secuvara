using Secuvara.Application.Audit;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Threats;

/// <summary>Remembers the threat lists and the last copy of each.</summary>
public interface IThreatListStore
{
    /// <summary>Returns the lists in the order of their names.</summary>
    Task<IReadOnlyList<ThreatList>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Returns the stored copies by the names of their lists.</summary>
    Task<IReadOnlyDictionary<string, string>> LoadContentsAsync(CancellationToken cancellationToken);

    /// <summary>Adds a list, or replaces the one with the same name and forgets its copy.</summary>
    Task SaveAsync(ThreatList list, AuditEntry audit, CancellationToken cancellationToken);

    Task RemoveAsync(string name, AuditEntry audit, CancellationToken cancellationToken);

    /// <summary>
    /// Saves how the last attempt went, unless the list was removed or got another address in the
    /// meantime.
    /// </summary>
    /// <param name="list">The list after the attempt.</param>
    /// <param name="content">The new copy, or null to keep the old one.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    Task SaveAttemptAsync(ThreatList list, string? content, CancellationToken cancellationToken);
}
