using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;
using Secuvara.Domain.Testing;

namespace Secuvara.Application.Incidents;

public interface IIncidentReader
{
    /// <summary>Returns the most recently active incidents first.</summary>
    Task<IReadOnlyList<IncidentSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Returns one page of the incidents that match, most recently active first.</summary>
    Task<IncidentPage> SearchAsync(IncidentQuery query, CancellationToken cancellationToken);

    /// <summary>Returns the alerts that match, the ones that were noticed last first.</summary>
    Task<IReadOnlyList<RecentAlert>> ListAlertsAsync(AlertQuery query, CancellationToken cancellationToken);

    Task<IncidentDetails?> FindAsync(long id, CancellationToken cancellationToken);

    /// <summary>Returns those of the incidents that still exist.</summary>
    Task<IReadOnlyList<IncidentSummary>> GetAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    /// <summary>Returns all incidents with activity in the period, most recently active first.</summary>
    Task<IReadOnlyList<IncidentSummary>> ListActiveAsync(ReportPeriod period, CancellationToken cancellationToken);

    /// <summary>Counts the incidents of the period by what they were aimed at, most first.</summary>
    Task<IReadOnlyList<TargetCount>> CountByTargetAsync(ReportPeriod period, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Severity, int>> CountOpenAsync(CancellationToken cancellationToken);

    /// <summary>Counts the open incidents by how far they got.</summary>
    Task<IReadOnlyDictionary<AttackStage, int>> CountOpenByStageAsync(CancellationToken cancellationToken);

    /// <summary>Counts the incidents that started since then.</summary>
    Task<int> CountStartedAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Counts failed logins by hour. Hours without any are left out.</summary>
    Task<IReadOnlyDictionary<DateTimeOffset, int>> CountFailedLoginsByHourAsync(
        DateTimeOffset since, CancellationToken cancellationToken);
}

/// <param name="Statuses">Empty means all.</param>
/// <param name="MinimumSeverity">Leaves out less serious incidents.</param>
/// <param name="Source">Part of the source address, or null for all.</param>
/// <param name="Page">Starts at one.</param>
/// <param name="PageSize">The number of incidents on a page.</param>
/// <param name="Assignee">The name of the user who takes care of them, or null for all.</param>
/// <param name="RuleIds">Leaves out incidents that satisfied none of these rules, or null for all.</param>
public sealed record IncidentQuery(
    IReadOnlyCollection<IncidentStatus> Statuses,
    Severity MinimumSeverity,
    string? Source,
    int Page,
    int PageSize,
    string? Assignee = null,
    IReadOnlyCollection<string>? RuleIds = null);

public sealed record IncidentPage(IReadOnlyList<IncidentSummary> Incidents, int Total);

/// <param name="MinimumSeverity">Leaves out less serious alerts.</param>
/// <param name="Text">Part of the source address or of the name of the machine, or null for all.</param>
/// <param name="Limit">The most alerts to return.</param>
public sealed record AlertQuery(Severity MinimumSeverity, string? Text, int Limit);

/// <param name="Alert">The alert itself.</param>
/// <param name="Pentest">The authorized test its incident belongs to, or null for a real attack.</param>
public sealed record RecentAlert(Alert Alert, Pentest? Pentest);

/// <param name="Incident">The incident itself.</param>
/// <param name="RuleIds">Most serious first.</param>
/// <param name="Pentest">The authorized test it belongs to, or null for a real attack.</param>
public sealed record IncidentSummary(Incident Incident, IReadOnlyList<string> RuleIds, Pentest? Pentest)
{
    public bool IsFalseAlarm => Incident.Status == IncidentStatus.FalsePositive;

    /// <summary>Whether it is neither a false alarm nor part of an authorized test.</summary>
    public bool IsAttack => !IsFalseAlarm && Pentest is null;
}

/// <param name="Source">The log where the attack left its traces.</param>
/// <param name="Host">The machine that was attacked.</param>
/// <param name="Incidents">The number of incidents.</param>
public sealed record TargetCount(string Source, string Host, int Incidents);

/// <param name="Alerts">Oldest first.</param>
/// <param name="Evidence">The events the alerts refer to, oldest first.</param>
/// <param name="Activities">Oldest first.</param>
/// <param name="Related">Other incidents of the same source, account or file, most recently active first.</param>
/// <param name="Pentest">The authorized test it belongs to, or null for a real attack.</param>
public sealed record IncidentDetails(
    Incident Incident,
    IReadOnlyList<Alert> Alerts,
    IReadOnlyList<SecurityEvent> Evidence,
    IReadOnlyList<IncidentActivity> Activities,
    IReadOnlyList<IncidentSummary> Related,
    Pentest? Pentest);
