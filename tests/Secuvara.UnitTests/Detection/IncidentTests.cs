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
    public void Names_every_machine_once()
    {
        var incident = Incident.Open(1, Alert(host: "web-1"));

        incident.Include(Alert(host: "db-1"));
        incident.Include(Alert(host: "web-1"));

        Assert.Equal(["web-1", "db-1"], incident.Hosts);
        Assert.Equal("web-1, db-1", incident.HostText);

        incident.Include(Alert(host: "mail-1"));
        incident.Include(Alert(host: "mail-2"));

        Assert.Equal("web-1, db-1 +2", incident.HostText);
    }

    // Otherwise a mail about the first machine would be the last one, no matter where the attacker gets.
    [Fact]
    public void A_successful_step_on_another_machine_is_a_spread()
    {
        var incident = Incident.Open(1, Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded));
        Assert.False(incident.HasSpread);

        incident.Include(Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded));
        Assert.False(incident.HasSpread);

        incident.Include(Alert(host: "db-1"));
        Assert.False(incident.HasSpread);

        incident.Include(Alert(Severity.High, AttackStage.Persistence, AttackOutcome.Unknown, host: "mail-1"));
        Assert.True(incident.HasSpread);
    }

    // The machine had only been tried before.
    [Fact]
    public void A_machine_that_falls_later_is_a_spread_too()
    {
        var incident = Incident.Open(1, Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded));
        incident.Include(Alert(host: "db-1"));

        incident.Include(Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded, host: "db-1"));

        Assert.True(incident.HasSpread);
    }

    [Fact]
    public void Only_keeps_what_belongs_to_the_alerts_that_are_left()
    {
        var first = Alert(Severity.Low, AttackStage.Reconnaissance, AttackOutcome.Unknown, second: 10);
        var incident = Incident.Open(1, first);
        incident.Include(Alert(Severity.Critical, AttackStage.Access, AttackOutcome.LikelySucceeded, second: 90, host: "db-1"));

        incident.Recalculate([first]);

        Assert.Equal(
            (Severity.Low, AttackStage.Reconnaissance, AttackOutcome.Unknown),
            (incident.Severity, incident.Stage, incident.Outcome));
        Assert.Equal((Start.AddSeconds(10), Start.AddSeconds(10)), (incident.FirstSeenAtUtc, incident.LastSeenAtUtc));
        Assert.Equal(["server-1"], incident.Hosts);
        Assert.False(incident.HasSpread);
    }

    private static Alert Alert(DetectionEngine engine, SecurityEvent trigger) =>
        Assert.Single(engine.Process(trigger)).Alert;

    private static Alert Alert(
        Severity severity = Severity.Medium,
        AttackStage stage = AttackStage.AccessAttempt,
        AttackOutcome outcome = AttackOutcome.Attempted,
        double second = 0,
        string host = "server-1")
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

        return Assert.Single(new DetectionEngine([rule]).Process(Failure(second) with { Host = host })).Alert;
    }
}
