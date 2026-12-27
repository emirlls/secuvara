using Secuvara.Application.Blocking;
using Secuvara.Application.Mail;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Application.Threats;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Sensors;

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
    IWebhookStore webhooks,
    SelfTests selfTests,
    KnownThreats threats,
    AlertQueue alerts,
    TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(initialCount: 1);
    private readonly Dictionary<long, DetectionEngine> _engines = [];
    private IReadOnlyList<DetectionRule> _enabledRules = [];
    private readonly EventBudget _budget = new(timeProvider);
    private long? _lastIncidentId;

    public Task<string?> GetPositionAsync(EventSource source, CancellationToken cancellationToken) =>
        store.GetPositionAsync(source, cancellationToken);

    /// <param name="source">Where the events were read.</param>
    /// <param name="position">How far it has been read, or null when it has no position.</param>
    /// <param name="events">What was read, all from the sensor of the source.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="EventLimitException">The sensor of another machine sent too much.</exception>
    public async Task IngestAsync(
        EventSource source, string? position, IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var engine = await GetEngineAsync(source.SensorId, cancellationToken);
            var newEvents = await WithoutKnownAsync(source, [.. events.Where(IsRemarkable)], cancellationToken);

            // A self-test takes place on this machine only. Traces from another one were copied.
            if (source.SensorId == JoinedSensor.LocalId)
            {
                newEvents = await selfTests.TakeOutAsync(newEvents, _enabledRules, cancellationToken);
            }

            if (!_budget.TrySpend(source.SensorId, newEvents.Count))
            {
                throw new EventLimitException();
            }

            var changes = new Changes();

            foreach (var securityEvent in newEvents)
            {
                foreach (var detection in engine.Process(securityEvent))
                {
                    await CorrelateAsync(detection, changes, cancellationToken);
                }
            }

            var worse = changes.FindWorse();
            var notices = await CreateNoticesAsync(worse, cancellationToken);
            var webhookNotices = await CreateWebhookNoticesAsync(worse, cancellationToken);
            var result = changes.ToResult(source, position, newEvents, notices, webhookNotices);
            await store.CommitAsync(result, cancellationToken);
            alerts.Add(result.NewAlerts);
        }
        catch (Exception exception) when (exception is not EventLimitException)
        {
            // The engine may have seen events that were not saved. Start again from what was.
            _engines.Remove(source.SensorId);
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Applies a change of the rules from the next event on.</summary>
    public async Task ReloadRulesAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        _engines.Clear();
        _lock.Release();
    }

    /// <summary>Forgets what a sensor saw that is not coming back.</summary>
    public async Task ForgetAsync(long sensorId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        _engines.Remove(sensorId);
        _budget.Forget(sensorId);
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

            var remaining = await store.GetIncidentAsync(incidentId, cancellationToken);
            var separated = Incident.Open(await TakeIncidentIdAsync(cancellationToken), separate);
            remaining.Recalculate([.. alerts.Where(alert => alert != separate)]);
            await store.SeparateAsync(remaining, separated, separate, cancellationToken);
            return separated.Id;
        }
        finally
        {
            // They remember which incident the alert belonged to.
            _engines.Clear();
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private async Task<long> TakeIncidentIdAsync(CancellationToken cancellationToken)
    {
        var id = (_lastIncidentId ?? await store.GetLastIncidentIdAsync(cancellationToken)) + 1;
        _lastIncidentId = id;
        return id;
    }

    private async Task<DetectionEngine> GetEngineAsync(long sensorId, CancellationToken cancellationToken)
    {
        if (_engines.TryGetValue(sensorId, out var existing))
        {
            return existing;
        }

        await threats.EnsureLoadedAsync(cancellationToken);
        var values = (await settings.GetAsync(cancellationToken)).Values;
        _enabledRules = rules.FindEnabled(values);
        var memory = _enabledRules
            .Select(rule => rule.Condition.Within > rule.Cooldown ? rule.Condition.Within : rule.Cooldown)
            .DefaultIfEmpty(TimeSpan.Zero)
            .Max();

        var now = timeProvider.GetUtcNow();
        var history = await store.LoadHistoryAsync(sensorId, memory, now, cancellationToken);
        var engine = new DetectionEngine(_enabledRules, values.RuleExceptions, isListed: threats.IsListed);

        engine.Restore(history.Events, history.Alerts);
        await TeachKnownSourcesAsync(engine, sensorId, now, cancellationToken);
        return _engines[sensorId] = engine;
    }

    // Novelty rules need the sources an account is already known to use, from further back than the
    // ordinary memory reaches, so that only a later, unfamiliar source is reported.
    private async Task TeachKnownSourcesAsync(
        DetectionEngine engine, long sensorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var novelty = _enabledRules.Select(rule => rule.Condition).OfType<NoveltyCondition>().ToList();

        if (novelty.Count == 0)
        {
            return;
        }

        var types = novelty.Select(condition => condition.EventType).Distinct().ToArray();
        var since = now - novelty.Max(condition => condition.Learning);
        engine.LearnSources(await store.LoadKnownLoginSourcesAsync(sensorId, types, since, cancellationToken));
    }

    // Which addresses a machine connects to is nobody's business, unless one is known for attacks.
    // The threat lists are loaded together with the engine.
    private bool IsRemarkable(SecurityEvent securityEvent) =>
        securityEvent.Type != EventTypes.ConnectionOpened || threats.IsListed(securityEvent.SourceIp);

    // The sensor repeats a batch when the answer to it got lost.
    private async Task<IReadOnlyList<SecurityEvent>> WithoutKnownAsync(
        EventSource source, IReadOnlyList<SecurityEvent> events, CancellationToken cancellationToken)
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
            changes.Opened(alert, Incident.Open(await TakeIncidentIdAsync(cancellationToken), alert));
        }
        else
        {
            changes.Added(alert, existing);
        }
    }

    private async Task<IReadOnlyCollection<PendingNotice>> CreateNoticesAsync(
        IReadOnlyList<(Incident Incident, Severity? Before)> worse, CancellationToken cancellationToken)
    {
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

    private async Task<IReadOnlyCollection<PendingWebhookNotice>> CreateWebhookNoticesAsync(
        IReadOnlyList<(Incident Incident, Severity? Before)> worse, CancellationToken cancellationToken)
    {
        if (worse.Count == 0)
        {
            return [];
        }

        var now = timeProvider.GetUtcNow();

        return
        [
            .. from webhook in await webhooks.ListAsync(cancellationToken)
               from change in worse
               where webhook.WantsNotice(change.Incident.Severity, change.Before)
               select new PendingWebhookNotice
               {
                   WebhookName = webhook.Name,
                   IncidentId = change.Incident.Id,
                   CreatedAtUtc = now,
               },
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
        /// Returns the incidents that were opened, opened again, reached another machine or became more
        /// serious, with their severity before that. It is null for those that deserve attention as if
        /// they were new.
        /// </summary>
        public IReadOnlyList<(Incident Incident, Severity? Before)> FindWorse() =>
        [
            .. _newIncidents.Select(incident => (incident, (Severity?)null)),
            .. _changedIncidents.Where(change => IsLikeNew(change.Key) || change.Key.Severity > change.Value)
                .Select(change => (change.Key, IsLikeNew(change.Key) ? null : (Severity?)change.Value)),
        ];

        private static bool IsLikeNew(Incident incident) => incident.IsReopened || incident.HasSpread;

        public IngestionResult ToResult(
            EventSource source,
            string? position,
            IReadOnlyCollection<SecurityEvent> events,
            IReadOnlyCollection<PendingNotice> notices,
            IReadOnlyCollection<PendingWebhookNotice> webhookNotices) => new(
                source,
                position,
                events,
                _newAlerts,
                _changedAlerts,
                _newIncidents,
                _changedIncidents.Keys,
                notices,
                webhookNotices);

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
