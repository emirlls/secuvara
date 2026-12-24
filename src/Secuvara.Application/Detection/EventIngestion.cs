using Secuvara.Application.Mail;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Detection;

/// <summary>
/// Runs new events through detection and saves them together with their results and the position
/// of the source. Because that is one transaction, a crash can neither lose nor repeat an event.
/// </summary>
public sealed class EventIngestion(
    IDetectionStore store,
    RuleCatalog rules,
    ISettingsStore settings,
    IRecipientStore recipients,
    SelfTests selfTests,
    TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(initialCount: 1);
    private DetectionEngine? _engine;
    private IReadOnlyList<DetectionRule> _enabledRules = [];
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
            var newEvents = await selfTests.TakeOutAsync(
                await WithoutKnownAsync(source, events, cancellationToken), _enabledRules, cancellationToken);
            var changes = new Changes();

            foreach (var securityEvent in newEvents)
            {
                foreach (var detection in engine.Process(securityEvent))
                {
                    await CorrelateAsync(detection, changes, cancellationToken);
                }
            }

            var notices = await CreateNoticesAsync(changes, cancellationToken);
            await store.CommitAsync(changes.ToResult(source, position, newEvents, notices), cancellationToken);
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

    /// <summary>
    /// Gives an alert an incident of its own, because it only looked related. Returns the ID of the
    /// new incident, or null when there is no such alert or nothing would be left without it.
    /// </summary>
    public async Task<long?> SeparateAsync(long incidentId, Guid alertId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var alerts = await store.ListAlertsAsync(incidentId, cancellationToken);

            if (alerts.Count < 2 || alerts.FirstOrDefault(alert => alert.Id == alertId) is not { } separate)
            {
                return null;
            }

            // Knows the last ID that was given out.
            _engine ??= await RestoreEngineAsync(cancellationToken);
            var remaining = await store.GetIncidentAsync(incidentId, cancellationToken);
            var separated = Incident.Open(++_lastIncidentId, separate);
            remaining.Recalculate([.. alerts.Where(alert => alert != separate)]);
            await store.SeparateAsync(remaining, separated, separate, cancellationToken);
            return separated.Id;
        }
        finally
        {
            // It remembers which incident the alert belonged to.
            _engine = null;
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private async Task<DetectionEngine> RestoreEngineAsync(CancellationToken cancellationToken)
    {
        var disabled = (await settings.GetAsync(cancellationToken)).Values.DisabledRules;
        _enabledRules = [.. rules.Rules.Where(rule => !disabled.Contains(rule.Id))];
        var memory = _enabledRules
            .Select(rule => rule.Condition.Within > rule.Cooldown ? rule.Condition.Within : rule.Cooldown)
            .DefaultIfEmpty(TimeSpan.Zero)
            .Max();

        var history = await store.LoadHistoryAsync(memory, timeProvider.GetUtcNow(), cancellationToken);
        var engine = new DetectionEngine(_enabledRules);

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

            changes.Changed(alert, current);
            return;
        }

        var existing = changes.FindIncident(alert.Links)
            ?? await store.FindOpenIncidentAsync(
                alert.Links, alert.FirstEventAtUtc - Incident.CorrelationWindow, cancellationToken);

        if (existing is null)
        {
            changes.Opened(alert, Incident.Open(++_lastIncidentId, alert));
        }
        else
        {
            changes.Added(alert, existing);
        }
    }

    private async Task<IReadOnlyCollection<PendingNotice>> CreateNoticesAsync(
        Changes changes, CancellationToken cancellationToken)
    {
        var worse = changes.FindWorse();

        if (worse.Count == 0)
        {
            return [];
        }

        return
        [
            .. from recipient in await recipients.ListAsync(cancellationToken)
               from change in worse
               where recipient.WantsNotice(change.Incident.Severity, change.Before)
               select new PendingNotice { RecipientAddress = recipient.Address, IncidentId = change.Incident.Id },
        ];
    }

    private sealed class Changes
    {
        private readonly HashSet<Alert> _newAlerts = [];
        private readonly HashSet<Alert> _changedAlerts = [];
        private readonly HashSet<Incident> _newIncidents = [];
        private readonly Dictionary<Incident, Severity> _changedIncidents = [];

        private IEnumerable<Incident> Incidents => _newIncidents.Concat(_changedIncidents.Keys);

        public Incident? FindIncident(long id) => Incidents.FirstOrDefault(incident => incident.Id == id);

        public Incident? FindIncident(IReadOnlyCollection<string> links) =>
            Incidents.FirstOrDefault(incident => incident.Links.Intersect(links).Any());

        public void Opened(Alert alert, Incident incident)
        {
            _newAlerts.Add(alert);
            _newIncidents.Add(incident);
        }

        public void Added(Alert alert, Incident incident)
        {
            _newAlerts.Add(alert);
            Include(alert, incident);
        }

        public void Changed(Alert alert, Incident incident)
        {
            if (!_newAlerts.Contains(alert))
            {
                _changedAlerts.Add(alert);
            }

            Include(alert, incident);
        }

        /// <summary>
        /// Returns the incidents that were opened, opened again or became more serious, with their
        /// severity before that. It is null for those that nobody had to care about until now.
        /// </summary>
        public IReadOnlyList<(Incident Incident, Severity? Before)> FindWorse() =>
        [
            .. _newIncidents.Select(incident => (incident, (Severity?)null)),
            .. _changedIncidents.Where(change => change.Key.IsReopened || change.Key.Severity > change.Value)
                .Select(change => (change.Key, change.Key.IsReopened ? null : (Severity?)change.Value)),
        ];

        public IngestionResult ToResult(
            string source,
            string? position,
            IReadOnlyCollection<SecurityEvent> events,
            IReadOnlyCollection<PendingNotice> notices) =>
            new(source, position, events, _newAlerts, _changedAlerts, _newIncidents, _changedIncidents.Keys, notices);

        private void Include(Alert alert, Incident incident)
        {
            if (!_newIncidents.Contains(incident))
            {
                _changedIncidents.TryAdd(incident, incident.Severity);
            }

            incident.Include(alert);
        }
    }
}
