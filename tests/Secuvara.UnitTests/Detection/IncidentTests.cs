using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Detection;

public sealed class IncidentTests
{
    [Fact]
    public void Takes_the_most_serious_values_of_its_alerts()
    {
        var incident = Incident.Open(1, Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded));

        incident.Include(Alert(Severity.Medium, AttackStage.AccessAttempt, AttackOutcome.Attempted));

        Assert.Equal(Severity.Critical, incident.Severity);
        Assert.Equal(AttackStage.Access, incident.Stage);
        Assert.Equal(AttackOutcome.LikelySucceeded, incident.Outcome);
    }

    [Fact]
    public void Covers_the_time_of_all_its_alerts()
    {
        var incident = Incident.Open(1, Alert(second: 50));

        incident.Include(Alert(second: 10));
        incident.Include(Alert(second: 90));

        Assert.Equal(Start.AddSeconds(10), incident.FirstSeenAtUtc);
        Assert.Equal(Start.AddSeconds(90), incident.LastSeenAtUtc);
    }

    [Fact]
    public void Marks_its_alerts_as_its_own()
    {
        var alert = Alert();

        Incident.Open(42, alert);

        Assert.Equal(42, alert.IncidentId);
    }

    private static Alert Alert(
        Severity severity = Severity.Medium,
        AttackStage stage = AttackStage.AccessAttempt,
        AttackOutcome outcome = AttackOutcome.Attempted,
        double second = 0)
    {
        var rule = new DetectionRule
        {
            Id = "TEST",
            Version = 1,
            Severity = severity,
            Confidence = Confidence.High,
            Stage = stage,
            Outcome = outcome,
            GroupBy = RuleGrouping.Source,
            Cooldown = TimeSpan.Zero,
            Condition = new MatchCondition("auth.failure"),
        };

        return Assert.Single(new DetectionEngine([rule]).Process(Failure(second))).Alert;
    }
}
