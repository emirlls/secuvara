using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Detection;

/// <summary>
/// Runs new events through detection and saves them together with their results and the position
/// of the source. Because that is one transaction, a crash can neither lose nor repeat an event.
/// </summary>
public sealed class EventIngestion(
    IDetectionStore store, RuleCatalog rules, ISettingsStore settings, TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(initialCount: 1);
    private DetectionEngine? _engine;
    private long _lastIncidentId;

    public Task<string?> GetPositionAsync(string source, CancellationToken cancellationToken) =>
        store.GetPositionAsync(source, cancellationToken);

    public async Task IngestAsync(
        string source, string? position, IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var engine = _engine ??= await RestoreEngineAsync(cancellationToken);
            var newEvents = await WithoutKnownAsync(source, events, cancellationToken);
            var changes = new Changes();

            foreach (var securityEvent in newEvents)
            {
                foreach (var detection in engine.Process(securityEvent))
                {
                    await CorrelateAsync(detection, changes, cancellationToken);
                }
            }

            await store.CommitAsync(changes.ToResult(source, position, newEvents), cancellationToken);
        }
        catch
        {
            // The engine may have seen events that were not saved. Start again from what was.
            _engine = null;
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Applies a change of the enabled rules from the next event on.</summary>
    public async Task ReloadRulesAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        _engine = null;
        _lock.Release();
    }

    public void Dispose() => _lock.Dispose();

    private async Task<DetectionEngine> RestoreEngineAsync(CancellationToken cancellationToken)
    {
        var disabled = (await settings.GetAsync(cancellationToken)).Values.DisabledRules;
        var enabled = rules.Rules.Where(rule => !disabled.Contains(rule.Id)).ToList();
        var memory = enabled
            .Select(rule => rule.Condition.Within > rule.Cooldown ? rule.Condition.Within : rule.Cooldown)
            .DefaultIfEmpty(TimeSpan.Zero)
            .Max();

        var history = await store.LoadHistoryAsync(memory, timeProvider.GetUtcNow(), cancellationToken);
        var engine = new DetectionEngine(enabled);

        engine.Restore(history.Events, history.Alerts);
        _lastIncidentId = history.LastIncidentId;

        return engine;
    }

    // The sensor repeats a batch when the answer to it got lost.
    private async Task<IReadOnlyList<SecurityEvent>> WithoutKnownAsync(
        string source, IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        if (events.Count == 0)
        {
            return events;
        }

        var distinct = events.DistinctBy(e => e.SourceRef).ToList();
        var known = await store.FindKnownReferencesAsync(
            source, [.. distinct.Select(e => e.SourceRef)], cancellationToken);

        return [.. distinct.Where(e => !known.Contains(e.SourceRef))];
    }

    private async Task CorrelateAsync(DetectionResult detection, Changes changes, CancellationToken cancellationToken)
    {
        var alert = detection.Alert;

        if (!detection.IsNew)
        {
            var current = changes.FindIncident(alert.IncidentId)
                ?? await store.GetIncidentAsync(alert.IncidentId, cancellationToken);

            current.Include(alert);
            changes.Changed(alert, current);
            return;
        }

        var existing = changes.FindIncident(alert.GroupKey)
            ?? await store.FindOpenIncidentAsync(
                alert.GroupKey, alert.FirstEventAtUtc - Incident.CorrelationWindow, cancellationToken);

        if (existing is null)
        {
            changes.Opened(alert, Incident.Open(++_lastIncidentId, alert));
        }
        else
        {
            existing.Include(alert);
            changes.Added(alert, existing);
        }
    }

    private sealed class Changes
    {
        private readonly HashSet<Alert> _newAlerts = [];
        private readonly HashSet<Alert> _changedAlerts = [];
        private readonly HashSet<Incident> _newIncidents = [];
        private readonly HashSet<Incident> _changedIncidents = [];

        private IEnumerable<Incident> Incidents => _newIncidents.Concat(_changedIncidents);

        public Incident? FindIncident(long id) => Incidents.FirstOrDefault(incident => incident.Id == id);

        public Incident? FindIncident(string groupKey) =>
            Incidents.FirstOrDefault(incident => incident.GroupKey == groupKey);

        public void Opened(Alert alert, Incident incident)
        {
            _newAlerts.Add(alert);
            _newIncidents.Add(incident);
        }

        public void Added(Alert alert, Incident incident)
        {
            _newAlerts.Add(alert);
            MarkChanged(incident);
        }

        public void Changed(Alert alert, Incident incident)
        {
            if (!_newAlerts.Contains(alert))
            {
                _changedAlerts.Add(alert);
            }

            MarkChanged(incident);
        }

        public IngestionResult ToResult(string source, string? position, IReadOnlyCollection<SecurityEvent> events) =>
            new(source, position, events, _newAlerts, _changedAlerts, _newIncidents, _changedIncidents);

        private void MarkChanged(Incident incident)
        {
            if (!_newIncidents.Contains(incident))
            {
                _changedIncidents.Add(incident);
            }
        }
    }
}
