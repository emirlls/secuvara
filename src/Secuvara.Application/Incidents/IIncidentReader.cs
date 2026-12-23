using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Incidents;

public interface IIncidentReader
{
    /// <summary>Returns the most recently active incidents first.</summary>
    Task<IReadOnlyList<IncidentSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Returns one page of the incidents that match, most recently active first.</summary>
    Task<IncidentPage> SearchAsync(IncidentQuery query, CancellationToken cancellationToken);

    Task<IncidentDetails?> FindAsync(long id, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Severity, int>> CountOpenAsync(CancellationToken cancellationToken);

    /// <summary>Counts failed logins by hour. Hours without any are left out.</summary>
    Task<IReadOnlyDictionary<DateTimeOffset, int>> CountFailedLoginsByHourAsync(
        DateTimeOffset since, CancellationToken cancellationToken);
}

/// <param name="Statuses">Empty means all.</param>
/// <param name="MinimumSeverity">Leaves out less serious incidents.</param>
/// <param name="Source">Part of the source address, or null for all.</param>
/// <param name="Page">Starts at one.</param>
/// <param name="PageSize">The number of incidents on a page.</param>
public sealed record IncidentQuery(
    IReadOnlyCollection<IncidentStatus> Statuses, Severity MinimumSeverity, string? Source, int Page, int PageSize);

public sealed record IncidentPage(IReadOnlyList<IncidentSummary> Incidents, int Total);

/// <param name="RuleIds">Most serious first.</param>
public sealed record IncidentSummary(Incident Incident, IReadOnlyList<string> RuleIds);

/// <param name="Alerts">Oldest first.</param>
/// <param name="Evidence">The events the alerts refer to, oldest first.</param>
/// <param name="Activities">Oldest first.</param>
public sealed record IncidentDetails(
    Incident Incident,
    IReadOnlyList<Alert> Alerts,
    IReadOnlyList<SecurityEvent> Evidence,
    IReadOnlyList<IncidentActivity> Activities);
