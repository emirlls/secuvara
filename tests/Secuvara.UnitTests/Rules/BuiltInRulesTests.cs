using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Infrastructure.Rules;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Rules;

public sealed class BuiltInRulesTests
{
    private static readonly IReadOnlyList<DetectionRule> s_rules = BuiltInRules.Load();

    [Fact]
    public void All_expected_rules_are_present() =>
        Assert.Equal(
            ["AUTH-001", "AUTH-002", "AUTH-003", "SELF-001", "SELF-002"],
            s_rules.Select(rule => rule.Id).Order());

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void Every_rule_is_explained_in_every_language(string language)
    {
        var texts = BuiltInRules.LoadTexts()[language];

        Assert.Equal(s_rules.Select(rule => rule.Id).Order(), texts.Keys.Order());
        Assert.All(texts.Values, text =>
        {
            Assert.NotEmpty(text.Title);
            Assert.NotEmpty(text.Description);
            Assert.NotEmpty(text.Advice);
        });
    }

    [Fact]
    public void Password_guessing_is_detected() =>
        Assert.Equal(["AUTH-001"], Detect(Failures(10, secondsApart: 1)));

    [Fact]
    public void Password_guessing_without_a_known_address_is_detected() =>
        Assert.Equal(["AUTH-001"], Detect(Failures(10, secondsApart: 1, ip: null)));

    [Fact]
    public void Nine_failures_are_not_reported() =>
        Assert.Empty(Detect(Failures(9, secondsApart: 1)));

    [Fact]
    public void Slow_failures_are_not_reported() =>
        Assert.Empty(Detect(Failures(20, secondsApart: 60)));

    [Fact]
    public void Trying_many_accounts_is_detected() =>
        Assert.Equal(["AUTH-002"], Detect([.. Enumerable.Range(0, 8).Select(i => Failure(i * 60, user: $"user{i}"))]));

    [Fact]
    public void Seven_accounts_are_not_reported() =>
        Assert.Empty(Detect([.. Enumerable.Range(0, 7).Select(i => Failure(i * 60, user: $"user{i}"))]));

    [Fact]
    public void A_guessed_password_is_detected() =>
        Assert.Contains("AUTH-003", Detect([.. Failures(10, secondsApart: 1), Success(11)]));

    [Fact]
    public void A_forgotten_password_is_not_reported() =>
        Assert.Empty(Detect([.. Failures(4, secondsApart: 5), Success(30)]));

    [Fact]
    public void A_login_without_a_known_address_is_not_linked_to_failures() =>
        Assert.DoesNotContain(
            "AUTH-003", Detect([.. Failures(10, secondsApart: 1, ip: null), Success(11, ip: null)]));

    [Fact]
    public void A_cleared_log_is_reported() =>
        Assert.Equal(["SELF-002"], Detect(Create(EventTypes.LogCleared, 0)));

    [Fact]
    public void Lost_visibility_is_reported() =>
        Assert.Equal(["SELF-001"], Detect(Create(EventTypes.VisibilityLost, 0)));

    [Fact]
    public void A_normal_login_is_not_reported() =>
        Assert.Empty(Detect(Success(0)));

    private static SecurityEvent[] Failures(int count, double secondsApart, string? ip = Attacker) =>
        [.. Enumerable.Range(0, count).Select(i => Failure(i * secondsApart, ip))];

    private static IEnumerable<string> Detect(params SecurityEvent[] events)
    {
        var engine = new DetectionEngine(s_rules);
        return [.. events.SelectMany(engine.Process).Where(d => d.IsNew).Select(d => d.Alert.RuleId).Order()];
    }
}
