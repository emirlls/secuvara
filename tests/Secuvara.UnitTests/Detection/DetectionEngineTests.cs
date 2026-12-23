using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Detection;

public sealed class DetectionEngineTests
{
    private static readonly DetectionRule s_threshold = Rule(
        "THRESHOLD",
        new ThresholdCondition(EventTypes.AuthenticationFailure, 3, TimeSpan.FromSeconds(60), DistinctBy: null),
        allowUnknownSource: true);

    private static readonly DetectionRule s_distinct = Rule(
        "DISTINCT",
        new ThresholdCondition(EventTypes.AuthenticationFailure, 3, TimeSpan.FromSeconds(60), DistinctBy: EventField.User));

    private static readonly DetectionRule s_sequence = Rule(
        "SEQUENCE",
        new SequenceCondition(
            EventTypes.AuthenticationFailure, 3, EventTypes.AuthenticationSuccess, TimeSpan.FromSeconds(60)));

    [Fact]
    public void Threshold_raises_one_alert_when_the_count_is_reached()
    {
        var events = new[] { Failure(0), Failure(1), Failure(2) };

        var alert = Assert.Single(Run(s_threshold, events));

        Assert.Equal(Attacker, alert.SourceIp);
        Assert.Equal(3, alert.EventCount);
        Assert.Equal(Start, alert.FirstEventAtUtc);
        Assert.Equal(events.Select(e => e.Id), alert.EvidenceIds);
    }

    [Fact]
    public void Threshold_stays_quiet_below_the_count() =>
        Assert.Empty(Run(s_threshold, Failure(0), Failure(1)));

    [Fact]
    public void Threshold_includes_the_edge_of_the_window() =>
        Assert.Single(Run(s_threshold, Failure(0), Failure(30), Failure(60)));

    [Fact]
    public void Threshold_ignores_events_outside_the_window() =>
        Assert.Empty(Run(s_threshold, Failure(0), Failure(30), Failure(60.1)));

    [Fact]
    public void Events_from_before_the_clock_was_set_back_do_not_count() =>
        Assert.Empty(Run(s_threshold, Failure(7200), Failure(7201), Failure(0)));

    [Fact]
    public void Setting_the_clock_back_does_not_silence_alerts() =>
        Assert.Equal(2, Run(
            s_threshold,
            Failure(7200), Failure(7201), Failure(7202),
            Failure(0), Failure(1), Failure(2)).Count);

    [Fact]
    public void Threshold_counts_every_source_separately() =>
        Assert.Empty(Run(s_threshold, Failure(0), Failure(1), Failure(2, ip: "198.51.100.1")));

    [Fact]
    public void Threshold_ignores_other_event_types() =>
        Assert.Empty(Run(s_threshold, Failure(0), Failure(1), Success(2)));

    [Fact]
    public void An_ongoing_attack_extends_its_alert_instead_of_raising_more()
    {
        var alert = Assert.Single(Run(s_threshold, [.. Enumerable.Range(0, 100).Select(i => Failure(i))]));

        Assert.Equal(100, alert.EventCount);
        Assert.Equal(Start.AddSeconds(99), alert.LastEventAtUtc);
        Assert.Equal(3, alert.EvidenceIds.Count);
    }

    [Fact]
    public void An_attack_after_the_cooldown_raises_a_new_alert()
    {
        var later = s_threshold.Cooldown.TotalSeconds + 100;

        Assert.Equal(2, Run(
            s_threshold,
            Failure(0), Failure(1), Failure(2),
            Failure(later), Failure(later + 1), Failure(later + 2)).Count);
    }

    [Fact]
    public void Events_without_a_source_are_grouped_when_the_rule_allows_it()
    {
        var alert = Assert.Single(Run(s_threshold, Failure(0, ip: null), Failure(1, ip: null), Failure(2, ip: null)));

        Assert.Null(alert.SourceIp);
    }

    [Fact]
    public void Events_without_a_source_are_skipped_otherwise() =>
        Assert.Empty(Run(
            s_distinct,
            Failure(0, ip: null, user: "a"), Failure(1, ip: null, user: "b"), Failure(2, ip: null, user: "c")));

    [Fact]
    public void Distinct_users_raise_an_alert() =>
        Assert.Single(Run(s_distinct, Failure(0, user: "a"), Failure(1, user: "b"), Failure(2, user: "c")));

    [Fact]
    public void The_same_user_counts_once_regardless_of_case() =>
        Assert.Empty(Run(
            s_distinct, Failure(0, user: "a"), Failure(1, user: "A"), Failure(2, user: "b"), Failure(3, user: "B")));

    [Fact]
    public void Sequence_raises_an_alert_for_a_success_after_enough_failures()
    {
        var success = Success(3);

        var alert = Assert.Single(Run(s_sequence, Failure(0), Failure(1), Failure(2), success));

        Assert.Equal(4, alert.EventCount);
        Assert.Equal(success.Id, alert.EvidenceIds[^1]);
    }

    [Fact]
    public void Sequence_accepts_a_few_typing_mistakes() =>
        Assert.Empty(Run(s_sequence, Failure(0), Failure(1), Success(2)));

    [Fact]
    public void Sequence_ignores_failures_outside_the_window() =>
        Assert.Empty(Run(s_sequence, Failure(0), Failure(1), Failure(2), Success(61)));

    [Fact]
    public void Sequence_ignores_a_success_from_another_source() =>
        Assert.Empty(Run(s_sequence, Failure(0), Failure(1), Failure(2), Success(3, ip: "198.51.100.1")));

    [Fact]
    public void Sequence_does_not_report_the_same_failures_twice()
    {
        var alert = Assert.Single(Run(s_sequence, Failure(0), Failure(1), Failure(2), Success(3), Success(4)));

        Assert.Equal(4, alert.EventCount);
    }

    [Fact]
    public void Restoring_continues_counting_where_the_engine_stopped()
    {
        var engine = new DetectionEngine([s_threshold]);

        engine.Restore([Failure(0), Failure(1)], []);

        Assert.True(Assert.Single(engine.Process(Failure(2))).IsNew);
    }

    [Fact]
    public void Restoring_does_not_report_a_known_attack_again()
    {
        SecurityEvent[] events = [Failure(0), Failure(1), Failure(2)];
        var known = Run(s_threshold, events);
        var engine = new DetectionEngine([s_threshold]);

        engine.Restore(events, known);

        Assert.False(Assert.Single(engine.Process(Failure(3))).IsNew);
    }

    [Fact]
    public void Tracked_sources_are_limited()
    {
        var engine = new DetectionEngine([s_threshold], maxTrackedSources: 10);
        engine.Process(Failure(0, ip: "198.51.100.1"));
        engine.Process(Failure(1, ip: "198.51.100.1"));

        for (var i = 0; i < 50; i++)
        {
            engine.Process(Failure(2 + (i * 0.01), ip: $"192.0.2.{i}"));
        }

        Assert.Empty(engine.Process(Failure(3, ip: "198.51.100.1")));
    }

    private static List<Alert> Run(DetectionRule rule, params SecurityEvent[] events)
    {
        var engine = new DetectionEngine([rule]);
        return [.. events.SelectMany(engine.Process).Where(d => d.IsNew).Select(d => d.Alert)];
    }

    private static DetectionRule Rule(string id, RuleCondition condition, bool allowUnknownSource = false) => new()
    {
        Id = id,
        Version = 1,
        Severity = Severity.Medium,
        Confidence = Confidence.Medium,
        Stage = AttackStage.AccessAttempt,
        Outcome = AttackOutcome.Attempted,
        GroupBy = RuleGrouping.Source,
        AllowUnknownSource = allowUnknownSource,
        Cooldown = TimeSpan.FromMinutes(30),
        Condition = condition,
    };
}
