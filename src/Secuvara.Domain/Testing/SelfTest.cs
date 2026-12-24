using System.Net;
using Secuvara.Domain.Events;

namespace Secuvara.Domain.Testing;

/// <summary>
/// Harmless traces that an administrator leaves on this machine to see whether Secuvara notices
/// them. They carry a secret mark, so they are never mistaken for an attack, and no attack for them.
/// </summary>
public sealed class SelfTest
{
    /// <summary>How long traces count. Some web servers write their log only once a minute.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan s_clockTolerance = TimeSpan.FromMinutes(1);

    private SelfTest()
    {
    }

    public long Id { get; private set; }

    /// <summary>The mark that every trace contains.</summary>
    public string Mark { get; private set; } = null!;

    public DateTimeOffset StartedAtUtc { get; private set; }

    public string StartedBy { get; private set; } = null!;

    public SelfTestCheck Login { get; private set; } = new() { Kind = SelfTestKind.Login };

    public SelfTestCheck Website { get; private set; } = new() { Kind = SelfTestKind.Website };

    public IReadOnlyList<SelfTestCheck> Checks => [Login, Website];

    public static SelfTest Start(string mark, string startedBy, DateTimeOffset now) => new()
    {
        Mark = mark,
        StartedBy = startedBy,
        StartedAtUtc = now,
    };

    /// <summary>
    /// Whether an event is a trace of this test. The mark alone is not enough, because it could be
    /// read from a log later.
    /// </summary>
    public bool Owns(SecurityEvent securityEvent) =>
        securityEvent.OccurredAtUtc >= StartedAtUtc - s_clockTolerance
        && securityEvent.OccurredAtUtc < StartedAtUtc + Duration
        && (securityEvent.SourceIp is null || IPAddress.IsLoopback(IPAddress.Parse(securityEvent.SourceIp)))
        && (Contains(securityEvent.User) || Contains(securityEvent.Target));

    /// <param name="securityEvent">One of the traces.</param>
    /// <param name="ruleIds">The rules that it satisfied.</param>
    public void Notice(SecurityEvent securityEvent, IEnumerable<string> ruleIds) =>
        (securityEvent.Type == EventTypes.AuthenticationFailure ? Login : Website).Notice(securityEvent, ruleIds);

    public void Record(SelfTestKind kind, TraceState trace) => Checks.Single(check => check.Kind == kind).Trace = trace;

    public SelfTestOutcome OutcomeOf(SelfTestCheck check, DateTimeOffset now) => check switch
    {
        { NoticedAtUtc: not null } => SelfTestOutcome.Noticed,
        { Trace: TraceState.NothingToTest } => SelfTestOutcome.NothingToTest,
        { Trace: TraceState.Failed } => SelfTestOutcome.Failed,
        _ when now - StartedAtUtc < Duration => SelfTestOutcome.Waiting,

        // The command was interrupted before it could say what it did.
        { Trace: TraceState.Unknown } => SelfTestOutcome.Failed,
        _ => SelfTestOutcome.Missed,
    };

    private bool Contains(string? text) => text?.Contains(Mark, StringComparison.OrdinalIgnoreCase) == true;
}

public sealed class SelfTestCheck
{
    public SelfTestKind Kind { get; init; }

    public TraceState Trace { get; set; }

    /// <summary>The log in which the trace was found.</summary>
    public string? Source { get; private set; }

    public DateTimeOffset? NoticedAtUtc { get; private set; }

    public List<string> RuleIds { get; private set; } = [];

    internal void Notice(SecurityEvent securityEvent, IEnumerable<string> ruleIds)
    {
        Source ??= securityEvent.Source;
        NoticedAtUtc ??= securityEvent.ObservedAtUtc;
        RuleIds = [.. RuleIds.Union(ruleIds)];
    }
}

public enum SelfTestKind
{
    /// <summary>One refused login. The rules want many, so none of them is satisfied.</summary>
    Login = 0,

    /// <summary>One request that looks like SQL injection, for a page that does not exist.</summary>
    Website = 1,
}

/// <summary>What the command line could do on the machine.</summary>
public enum TraceState
{
    Unknown = 0,
    Left = 1,

    /// <summary>There is no such service, or it does not accept what the test does.</summary>
    NothingToTest = 2,
    Failed = 3,
}

public enum SelfTestOutcome
{
    Waiting,
    Noticed,
    Missed,
    NothingToTest,

    /// <summary>The trace could not be left, so this says nothing about Secuvara.</summary>
    Failed,
}
