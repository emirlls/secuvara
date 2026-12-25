using Secuvara.Application.Mail;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Detection;

/// <summary>What detection needs to remember. Only <see cref="EventIngestion"/> writes to it.</summary>
public interface IDetectionStore
{
    /// <summary>Returns how far a source has been read, or null when it is new.</summary>
    Task<string?> GetPositionAsync(EventSource source, CancellationToken cancellationToken);

    /// <summary>
    /// Loads what a sensor saw in the given time before its last saved event. Counting from there and
    /// not from now matters when one of both was down: the sensor continues where it stopped.
    /// </summary>
    Task<DetectionHistory> LoadHistoryAsync(
        long sensorId, TimeSpan duration, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Returns the highest incident ID in use, or zero.</summary>
    Task<long> GetLastIncidentIdAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns one event for each source a sensor's accounts have signed in from since the given time,
    /// so that a novelty rule knows which sources are already familiar.
    /// </summary>
    Task<IReadOnlyList<SecurityEvent>> LoadKnownLoginSourcesAsync(
        long sensorId, IReadOnlyCollection<string> eventTypes, DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> FindKnownReferencesAsync(
        EventSource source, IReadOnlyCollection<string> sourceRefs, CancellationToken cancellationToken);

    /// <summary>Returns the latest open incident that shares a link.</summary>
    Task<Incident?> FindOpenIncidentAsync(
        IReadOnlyCollection<string> links, DateTimeOffset seenAfter, CancellationToken cancellationToken);

    Task<Incident> GetIncidentAsync(long id, CancellationToken cancellationToken);

    /// <summary>Returns the alerts of an incident, or nothing when it does not exist.</summary>
    Task<IReadOnlyList<Alert>> ListAlertsAsync(long incidentId, CancellationToken cancellationToken);

    /// <summary>Saves an incident that was split off, together with what is left of the other one.</summary>
    Task SeparateAsync(Incident remaining, Incident separated, Alert alert, CancellationToken cancellationToken);

    /// <summary>Saves everything or nothing.</summary>
    Task CommitAsync(IngestionResult result, CancellationToken cancellationToken);
}

/// <param name="Events">Recent events, oldest first.</param>
/// <param name="Alerts">Alerts that may still be ongoing.</param>
public sealed record DetectionHistory(IReadOnlyList<SecurityEvent> Events, IReadOnlyList<Alert> Alerts);

/// <param name="Notices">Who must hear about the incidents.</param>
/// <param name="WebhookNotices">Which webhooks must hear about them.</param>
/// <param name="Position">How far the source has been read, or null when it has no position.</param>
public sealed record IngestionResult(
    EventSource Source,
    string? Position,
    IReadOnlyCollection<SecurityEvent> Events,
    IReadOnlyCollection<Alert> NewAlerts,
    IReadOnlyCollection<Alert> ChangedAlerts,
    IReadOnlyCollection<Incident> NewIncidents,
    IReadOnlyCollection<Incident> ChangedIncidents,
    IReadOnlyCollection<PendingNotice> Notices,
    IReadOnlyCollection<PendingWebhookNotice> WebhookNotices);
