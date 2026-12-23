using Secuvara.Application.Mail;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Detection;

/// <summary>What detection needs to remember. Only <see cref="EventIngestion"/> writes to it.</summary>
public interface IDetectionStore
{
    /// <summary>Returns how far a source has been read, or null when it is new.</summary>
    Task<string?> GetPositionAsync(string source, CancellationToken cancellationToken);

    /// <summary>
    /// Loads what happened in the given time before the last saved event. Counting from there and
    /// not from now matters when the server was down: the sensor continues where it stopped.
    /// </summary>
    Task<DetectionHistory> LoadHistoryAsync(
        TimeSpan duration, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> FindKnownReferencesAsync(
        string source, IReadOnlyCollection<string> sourceRefs, CancellationToken cancellationToken);

    Task<Incident?> FindOpenIncidentAsync(
        string groupKey, DateTimeOffset seenAfter, CancellationToken cancellationToken);

    Task<Incident> GetIncidentAsync(long id, CancellationToken cancellationToken);

    /// <summary>Saves everything or nothing.</summary>
    Task CommitAsync(IngestionResult result, CancellationToken cancellationToken);
}

/// <param name="Events">Recent events, oldest first.</param>
/// <param name="Alerts">Alerts that may still be ongoing.</param>
/// <param name="LastIncidentId">The highest incident ID in use, or zero.</param>
public sealed record DetectionHistory(
    IReadOnlyList<SecurityEvent> Events, IReadOnlyList<Alert> Alerts, long LastIncidentId);

/// <param name="Notices">Who must hear about the incidents.</param>
/// <param name="Position">How far the source has been read, or null when it has no position.</param>
public sealed record IngestionResult(
    string Source,
    string? Position,
    IReadOnlyCollection<SecurityEvent> Events,
    IReadOnlyCollection<Alert> NewAlerts,
    IReadOnlyCollection<Alert> ChangedAlerts,
    IReadOnlyCollection<Incident> NewIncidents,
    IReadOnlyCollection<Incident> ChangedIncidents,
    IReadOnlyCollection<PendingNotice> Notices);
