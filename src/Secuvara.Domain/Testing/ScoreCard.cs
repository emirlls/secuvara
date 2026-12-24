using Secuvara.Domain.Detection;

namespace Secuvara.Domain.Testing;

/// <summary>
/// Compares what the testers did with what was noticed. Only their list shows what was missed:
/// Secuvara cannot know about an attack that it did not see.
/// </summary>
public sealed record ScoreCard(IReadOnlyList<ActionResult> Results)
{
    /// <summary>The clocks of the testers and of this machine may differ, and logs arrive late.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public static ScoreCard Create(
        Pentest pentest, IEnumerable<PentestAction> actions, IReadOnlyCollection<Alert> alerts, DateTimeOffset now) =>
        new([.. actions.OrderBy(action => action.StartedAtUtc).ThenBy(action => action.Id)
            .Select(action => Judge(pentest, action, alerts, now))]);

    public int Count(ActionOutcome outcome) => Results.Count(result => result.Outcome == outcome);

    private static ActionResult Judge(
        Pentest pentest, PentestAction action, IReadOnlyCollection<Alert> alerts, DateTimeOffset now)
    {
        var rules = AttackKinds.RulesFor(action.Kind);
        var sameTime = alerts
            .Where(alert => alert.FirstEventAtUtc <= action.EndedAtUtc + Tolerance
                && alert.LastEventAtUtc >= action.StartedAtUtc - Tolerance)
            .ToList();

        // The address in a forged ARP answer is the one of the gateway, not the one of the testers.
        var expected = sameTime.Where(alert => rules.Contains(alert.RuleId)
            && (action.Kind == AttackKind.GatewaySpoofing || IsFromTesters(pentest, alert))).ToList();

        if (expected.Count > 0)
        {
            return new ActionResult(action, ActionOutcome.Detected, expected);
        }

        // Without an address, nothing connects an alert with the testers except its kind.
        var others = sameTime.Where(alert => alert.SourceIp is { } source && pentest.IsSource(source)).ToList();

        return others.Count > 0 ? new ActionResult(action, ActionOutcome.OnlyOthers, others)
            : now < action.EndedAtUtc + Tolerance ? new ActionResult(action, ActionOutcome.Waiting, [])
            : new ActionResult(action, ActionOutcome.Missed, []);
    }

    private static bool IsFromTesters(Pentest pentest, Alert alert) =>
        alert.SourceIp is null || pentest.IsSource(alert.SourceIp);
}

/// <param name="Action">What was done.</param>
/// <param name="Outcome">Whether it was noticed.</param>
/// <param name="Alerts">What the outcome is based on.</param>
public sealed record ActionResult(PentestAction Action, ActionOutcome Outcome, IReadOnlyList<Alert> Alerts);

public enum ActionOutcome
{
    /// <summary>A rule that looks for this kind of attack fired.</summary>
    Detected,

    /// <summary>The testers were noticed at that time, but not because of this.</summary>
    OnlyOthers,
    Missed,

    /// <summary>Too early to say.</summary>
    Waiting,
}
