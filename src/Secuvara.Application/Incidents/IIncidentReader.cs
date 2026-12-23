using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Incidents;

public interface IIncidentReader
{
    /// <summary>Returns the most recently active incidents first.</summary>
    Task<IReadOnlyList<IncidentSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    Task<IncidentDetails?> FindAsync(long id, CancellationToken cancellationToken);
}

public sealed record IncidentSummary(Incident Incident, IReadOnlyList<string> RuleIds);

/// <param name="Alerts">Oldest first.</param>
/// <param name="Evidence">The events the alerts refer to, oldest first.</param>
public sealed record IncidentDetails(
    Incident Incident, IReadOnlyList<Alert> Alerts, IReadOnlyList<SecurityEvent> Evidence);
