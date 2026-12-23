using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Infrastructure.Rules;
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

    [Fact]
    public void Knows_everything_that_connects_its_alerts()
    {
        var engine = new DetectionEngine(BuiltInRules.Load());
        var created = Alert(engine, Create(EventTypes.AdministratorAdded, 0, user: "anna", target: "mallory"));
        var incident = Incident.Open(1, created);
        Assert.Null(incident.SourceIp);

        incident.Include(Alert(engine, Create(EventTypes.WebUploadedScript, 5, Attacker) with { File = "/uploads/x.php" }));

        Assert.Equal(
            ["user:server-1:anna", $"ip:{Attacker}", "file:server-1:uploads/x.php"], incident.Links);
        Assert.Equal(Attacker, incident.SourceIp);
    }

    [Fact]
    public void Only_keeps_what_belongs_to_the_alerts_that_are_left()
    {
        var first = Alert(Severity.Low, AttackStage.Reconnaissance, AttackOutcome.Unknown, second: 10);
        var incident = Incident.Open(1, first);
        incident.Include(Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded, second: 90));

        incident.Recalculate([first]);

        Assert.Equal(
            (Severity.Low, AttackStage.Reconnaissance, AttackOutcome.Unknown),
            (incident.Severity, incident.Stage, incident.Outcome));
        Assert.Equal((Start.AddSeconds(10), Start.AddSeconds(10)), (incident.FirstSeenAtUtc, incident.LastSeenAtUtc));
    }

    private static Alert Alert(DetectionEngine engine, SecurityEvent trigger) =>
        Assert.Single(engine.Process(trigger)).Alert;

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
