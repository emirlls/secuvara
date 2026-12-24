using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Detection;

/// <summary>Adapts the rules to a company, for the command line and the web panel alike.</summary>
public sealed class RuleAdministration(
    ISettingsStore store, RuleCatalog rules, EventIngestion ingestion, TimeProvider timeProvider)
{
    private const int MaxExceptions = 200;
    private const int MaxTextLength = 500;

    /// <summary>Returns all rules as they apply now, in the order of their IDs.</summary>
    public async Task<IReadOnlyList<RuleStatus>> ListAsync(CancellationToken cancellationToken)
    {
        var settings = (await store.GetAsync(cancellationToken)).Values;
        var now = timeProvider.GetUtcNow();

        return
        [
            .. rules.Rules.OrderBy(rule => rule.Id, StringComparer.Ordinal).Select(rule => new RuleStatus(
                rule,
                !settings.DisabledRules.Contains(rule.Id),
                RuleCatalog.Adapt(rule, settings).Condition.Threshold,
                settings.RuleExceptions.Count(exception => exception.RuleId == rule.Id && exception.IsActiveAt(now)))),
        ];
    }

    public async Task<IReadOnlyList<RuleException>> ListExceptionsAsync(CancellationToken cancellationToken) =>
        (await store.GetAsync(cancellationToken)).Values.RuleExceptions;

    public Task<RuleChange> SetEnabledAsync(
        Actor actor, string ruleId, bool enabled, CancellationToken cancellationToken) => ChangeAsync(
        actor,
        settings =>
        {
            if (Find(ruleId) is null)
            {
                return new Change(RuleChange.NotFound);
            }

            if (settings.DisabledRules.Contains(ruleId) != enabled)
            {
                return new Change(RuleChange.Saved);
            }

            IReadOnlyList<string> disabled = enabled
                ? [.. settings.DisabledRules.Where(id => id != ruleId)]
                : [.. settings.DisabledRules, ruleId];

            return new Change(
                RuleChange.Saved,
                settings with { DisabledRules = disabled },
                AuditActions.RuleEnabledChanged,
                ruleId,
                OnOff(!enabled),
                OnOff(enabled));
        },
        cancellationToken);

    /// <param name="actor">Who makes the change.</param>
    /// <param name="ruleId">A rule that counts.</param>
    /// <param name="threshold">The new threshold, or null for the one that comes with the rule.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<RuleChange> SetThresholdAsync(
        Actor actor, string ruleId, RuleThreshold? threshold, CancellationToken cancellationToken) => ChangeAsync(
        actor,
        settings =>
        {
            if (Find(ruleId) is not { } rule)
            {
                return new Change(RuleChange.NotFound);
            }

            if (rule.Condition.Threshold is not { } original)
            {
                return new Change(RuleChange.NoThreshold);
            }

            if (threshold is { IsValid: false })
            {
                return new Change(RuleChange.InvalidThreshold);
            }

            var before = RuleCatalog.Adapt(rule, settings).Condition.Threshold!;
            var after = threshold ?? original;

            if (before == after)
            {
                return new Change(RuleChange.Saved);
            }

            var thresholds = settings.RuleThresholds.Where(pair => pair.Key != ruleId).ToDictionary();

            // Whoever goes back to the original also gets its improvements in later versions.
            if (after != original)
            {
                thresholds[ruleId] = after;
            }

            return new Change(
                RuleChange.Saved,
                settings with { RuleThresholds = thresholds },
                AuditActions.RuleThresholdChanged,
                ruleId,
                Describe(before),
                Describe(after));
        },
        cancellationToken);

    public Task<RuleChange> AddExceptionAsync(
        Actor actor, ExceptionValues values, CancellationToken cancellationToken) => ChangeAsync(
        actor,
        settings =>
        {
            if (Find(values.RuleId) is null)
            {
                return new Change(RuleChange.NotFound);
            }

            if (settings.RuleExceptions.Count >= MaxExceptions)
            {
                return new Change(RuleChange.TooManyExceptions);
            }

            var now = timeProvider.GetUtcNow();
            var (exception, error) = Read(values, settings.LastExceptionId + 1, actor, now);

            return exception is null ? new Change(error) : new Change(
                RuleChange.Saved,
                settings with
                {
                    LastExceptionId = exception.Id,
                    RuleExceptions = [.. settings.RuleExceptions, exception],
                },
                AuditActions.RuleExceptionAdded,
                exception.RuleId,
                After: Describe(exception));
        },
        cancellationToken);

    public Task<RuleChange> RemoveExceptionAsync(Actor actor, int id, CancellationToken cancellationToken) => ChangeAsync(
        actor,
        settings => settings.RuleExceptions.FirstOrDefault(exception => exception.Id == id) is { } removed
            ? new Change(
                RuleChange.Saved,
                settings with { RuleExceptions = [.. settings.RuleExceptions.Where(exception => exception != removed)] },
                AuditActions.RuleExceptionRemoved,
                removed.RuleId,
                Before: Describe(removed))
            : new Change(RuleChange.NotFound),
        cancellationToken);

    private async Task<RuleChange> ChangeAsync(
        Actor actor, Func<PanelSettings, Change> change, CancellationToken cancellationToken)
    {
        while (true)
        {
            var (current, version) = await store.GetAsync(cancellationToken);
            var (result, settings, action, target, before, after) = change(current);

            if (settings is null)
            {
                return result;
            }

            var audit = AuditEntry.Create(timeProvider.GetUtcNow(), actor, action!, target, before, after);

            if (await store.TrySaveAsync(settings, version, [audit], cancellationToken))
            {
                await ingestion.ReloadRulesAsync(cancellationToken);
                return result;
            }
        }
    }

    private DetectionRule? Find(string id) => rules.Rules.FirstOrDefault(rule => rule.Id == id);

    private static (RuleException? Exception, RuleChange Error) Read(
        ExceptionValues values, int id, Actor actor, DateTimeOffset now)
    {
        var source = Clean(values.Source);
        var user = Clean(values.User);
        var target = Clean(values.Target);
        var reason = Clean(values.Reason);

        if (source is null && user is null && target is null)
        {
            return (null, RuleChange.NothingExcepted);
        }

        var network = source is null ? null : TrustedNetwork.NormalizeSmall(source);

        if (source is not null && network is null)
        {
            return (null, RuleChange.InvalidSource);
        }

        if (!IsText(user) || !IsText(target) || (target is not null && !IsTarget(target)))
        {
            return (null, RuleChange.InvalidTarget);
        }

        if (reason is null || !IsText(reason))
        {
            return (null, RuleChange.NoReason);
        }

        if (values.ExpiresAt <= now)
        {
            return (null, RuleChange.AlreadyExpired);
        }

        return (new RuleException
        {
            Id = id,
            RuleId = values.RuleId,
            Source = network,
            User = user,
            Target = target,
            Reason = reason,
            CreatedBy = actor.Name,
            CreatedAtUtc = now,
            ExpiresAtUtc = values.ExpiresAt?.ToUniversalTime(),
        }, RuleChange.Saved);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static bool IsText(string? text) =>
        text is null || (text.Length <= MaxTextLength && !text.Any(char.IsControl));

    // "/*" would turn the rule off without anybody noticing.
    private static bool IsTarget(string target) =>
        target.IndexOf(RuleException.Wildcard) is var position
        && (position < 0 || position == target.Length - 1)
        && target.Any(char.IsLetterOrDigit);

    private static string OnOff(bool enabled) => enabled ? "on" : "off";

    private static string Describe(RuleThreshold threshold) => $"{threshold.Count} / {threshold.Minutes} min";

    private static string Describe(RuleException exception)
    {
        var parts = new[] { exception.Source, exception.User, exception.Target }.OfType<string>();
        var end = exception.ExpiresAtUtc is { } expires ? $" (- {expires:u})" : string.Empty;
        return $"#{exception.Id} {string.Join(" + ", parts)}{end}: {exception.Reason}";
    }

    /// <param name="Result">What to answer.</param>
    /// <param name="Settings">The changed settings, or null when there is nothing to save.</param>
    private sealed record Change(
        RuleChange Result,
        PanelSettings? Settings = null,
        string? Action = null,
        string? Target = null,
        string? Before = null,
        string? After = null);
}

/// <param name="Rule">The rule as it comes with Secuvara.</param>
/// <param name="IsEnabled">Whether it reports anything.</param>
/// <param name="Threshold">The threshold that applies, or null for a rule that does not count.</param>
/// <param name="Exceptions">The number of exceptions that apply now.</param>
public sealed record RuleStatus(DetectionRule Rule, bool IsEnabled, RuleThreshold? Threshold, int Exceptions);

public sealed record ExceptionValues(
    string RuleId, string? Source, string? User, string? Target, string? Reason, DateTimeOffset? ExpiresAt);

public enum RuleChange
{
    Saved,
    NotFound,

    /// <summary>The rule does not count anything.</summary>
    NoThreshold,
    InvalidThreshold,

    /// <summary>Neither a source nor a user nor a target was given.</summary>
    NothingExcepted,
    InvalidSource,
    InvalidTarget,
    NoReason,
    AlreadyExpired,
    TooManyExceptions,
}
