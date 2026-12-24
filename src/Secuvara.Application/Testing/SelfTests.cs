using System.Security.Cryptography;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Testing;

namespace Secuvara.Application.Testing;

/// <summary>
/// Follows the traces of self-tests. The command line leaves them, because the server must not be
/// able to connect to anything on request.
/// </summary>
public sealed class SelfTests(ISelfTestStore store, TimeProvider timeProvider) : IDisposable
{
    private const string MarkPrefix = "secuvara-selftest-";

    private readonly SemaphoreSlim _lock = new(initialCount: 1);
    private SelfTest? _latest;
    private bool _isLoaded;

    /// <summary>Starts a test, which takes the place of an earlier one.</summary>
    public Task<SelfTestStatus> StartAsync(Actor actor, CancellationToken cancellationToken) => RunAsync(
        async _ =>
        {
            var now = timeProvider.GetUtcNow();
            var test = SelfTest.Start(MarkPrefix + RandomNumberGenerator.GetHexString(16, lowercase: true), actor.Name, now);

            await store.AddAsync(
                test, AuditEntry.Create(now, actor, AuditActions.SelfTestStarted), cancellationToken);
            _latest = test;
            return Describe(test);
        },
        cancellationToken);

    /// <summary>Saves what could be tested. Returns null when another test has started since.</summary>
    public Task<SelfTestStatus?> RecordAsync(
        long id, IReadOnlyDictionary<SelfTestKind, TraceState> traces, CancellationToken cancellationToken) => RunAsync(
        async latest =>
        {
            if (latest?.Id != id)
            {
                return null;
            }

            foreach (var (kind, trace) in traces)
            {
                latest.Record(kind, trace);
            }

            await store.UpdateAsync(latest, cancellationToken);
            return Describe(latest);
        },
        cancellationToken);

    /// <summary>Returns the last test, or null when there has never been one.</summary>
    public Task<SelfTestStatus?> FindLatestAsync(CancellationToken cancellationToken) => RunAsync(
        latest => Task.FromResult(latest is null ? null : Describe(latest)), cancellationToken);

    /// <summary>
    /// Takes the traces of a test out of new events, so that they neither become incidents nor
    /// count anywhere, and returns the rest.
    /// </summary>
    /// <param name="events">New events, oldest first.</param>
    /// <param name="rules">The rules that are turned on.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    internal Task<IReadOnlyList<SecurityEvent>> TakeOutAsync(
        IReadOnlyList<SecurityEvent> events, IReadOnlyList<DetectionRule> rules, CancellationToken cancellationToken) => RunAsync(
        async latest =>
        {
            if (latest is null || events.Where(latest.Owns).ToList() is not { Count: > 0 } traces)
            {
                return events;
            }

            // With the real rules, but apart from everything that really happened.
            var engine = new DetectionEngine(rules);

            foreach (var trace in traces)
            {
                latest.Notice(trace, engine.Process(trace).Select(detection => detection.Alert.RuleId));
            }

            await store.UpdateAsync(latest, cancellationToken);
            return [.. events.Except(traces)];
        },
        cancellationToken);

    public void Dispose() => _lock.Dispose();

    private async Task<T> RunAsync<T>(Func<SelfTest?, Task<T>> action, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            if (!_isLoaded)
            {
                _latest = await store.FindLatestAsync(cancellationToken);
                _isLoaded = true;
            }

            return await action(_latest);
        }
        catch
        {
            // What was changed may not have been saved.
            _isLoaded = false;
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    private SelfTestStatus Describe(SelfTest test)
    {
        var now = timeProvider.GetUtcNow();

        return new SelfTestStatus(
            test.Id,
            test.Mark,
            test.StartedAtUtc,
            test.StartedBy,
            [
                .. test.Checks.Select(check => new CheckStatus(
                    check.Kind, test.OutcomeOf(check, now), check.Source, check.NoticedAtUtc, check.RuleIds)),
            ]);
    }
}

public sealed record SelfTestStatus(
    long Id, string Mark, DateTimeOffset StartedAtUtc, string StartedBy, IReadOnlyList<CheckStatus> Checks);

/// <param name="Kind">What was tried.</param>
/// <param name="Outcome">Whether it was noticed.</param>
/// <param name="Source">The log in which it was found, if it was.</param>
/// <param name="NoticedAtUtc">When it was found.</param>
/// <param name="RuleIds">The rules that it satisfied.</param>
public sealed record CheckStatus(
    SelfTestKind Kind,
    SelfTestOutcome Outcome,
    string? Source,
    DateTimeOffset? NoticedAtUtc,
    IReadOnlyList<string> RuleIds);
