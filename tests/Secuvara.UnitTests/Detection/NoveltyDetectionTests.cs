using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Detection;

public sealed class NoveltyDetectionTests
{
    private static readonly DetectionRule Rule = new()
    {
        Id = "TEST-001",
        Version = 1,
        Severity = Severity.Medium,
        Confidence = Confidence.Medium,
        Stage = AttackStage.Access,
        Outcome = AttackOutcome.LikelySucceeded,
        GroupBy = RuleGrouping.Account,
        Cooldown = TimeSpan.FromHours(12),
        Condition = new NoveltyCondition(EventTypes.AuthenticationSuccess, TimeSpan.FromDays(90)),
    };

    [Fact]
    public void The_first_source_of_an_account_is_only_learned() =>
        Assert.Empty(Detect(Success(0, "203.0.113.7", "anna")));

    [Fact]
    public void Another_address_on_the_same_network_is_not_new() =>
        Assert.Empty(Detect(Success(0, "203.0.113.7", "anna"), Success(60, "203.0.113.200", "anna")));

    [Fact]
    public void A_new_network_for_a_known_account_is_reported() =>
        Assert.Equal(["TEST-001"], Detect(Success(0, "203.0.113.7", "anna"), Success(60, "198.51.100.4", "anna")));

    [Fact]
    public void Accounts_are_learned_on_their_own() =>
        Assert.Empty(Detect(Success(0, "203.0.113.7", "anna"), Success(60, "198.51.100.4", "bert")));

    [Fact]
    public void A_login_without_an_address_cannot_be_a_known_place() =>
        Assert.Empty(Detect(Success(0, null, "anna"), Success(60, "198.51.100.4", "anna")));

    [Fact]
    public void A_source_that_was_taught_is_already_known()
    {
        var engine = new DetectionEngine([Rule]);
        engine.LearnSources([Success(-1000, "203.0.113.7", "anna")]);

        Assert.Empty(New(engine, Success(0, "203.0.113.90", "anna")));
        Assert.Equal(["TEST-001"], New(engine, Success(60, "198.51.100.4", "anna")));

        static string[] New(DetectionEngine engine, SecurityEvent securityEvent) =>
            [.. engine.Process(securityEvent).Where(d => d.IsNew).Select(d => d.Alert.RuleId)];
    }

    private static IEnumerable<string> Detect(params SecurityEvent[] events)
    {
        var engine = new DetectionEngine([Rule]);
        return [.. events.SelectMany(engine.Process).Where(d => d.IsNew).Select(d => d.Alert.RuleId)];
    }
}
