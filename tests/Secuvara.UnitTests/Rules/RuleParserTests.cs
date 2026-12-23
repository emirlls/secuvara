using Secuvara.Domain.Detection;
using Secuvara.Infrastructure.Rules;

namespace Secuvara.UnitTests.Rules;

public sealed class RuleParserTests
{
    private const string Valid = """
        id: TEST-001
        version: 2
        type: threshold
        event: auth.failure
        count: 5
        within: 90s
        groupBy: source
        cooldown: 1h
        severity: high
        confidence: low
        stage: reconnaissance
        outcome: attempted
        mitre: [T1110]
        """;

    [Fact]
    public void Reads_a_valid_rule()
    {
        var rule = RuleParser.Parse(Valid);

        Assert.Equal("TEST-001", rule.Id);
        Assert.Equal(2, rule.Version);
        Assert.Equal(Severity.High, rule.Severity);
        Assert.Equal(TimeSpan.FromHours(1), rule.Cooldown);
        Assert.Equal(["T1110"], rule.MitreTechniques);
        Assert.Equal(
            new ThresholdCondition("auth.failure", 5, TimeSpan.FromSeconds(90), DistinctBy: null),
            rule.Condition);
    }

    [Theory]
    [InlineData("id: TEST-001", "id: ../../etc")]
    [InlineData("version: 2", "version: 0")]
    [InlineData("type: threshold", "type: script")]
    [InlineData("type: threshold", "type: sequence")]
    [InlineData("event: auth.failure", "event: made.up")]
    [InlineData("count: 5", "count: 1")]
    [InlineData("count: 5", "count: 1000000")]
    [InlineData("within: 90s", "within: soon")]
    [InlineData("within: 90s", "within: 30h")]
    [InlineData("severity: high", "severity: 99")]
    [InlineData("severity: high", "severity: high\ndistinct: excerpt")]
    [InlineData("severity: high", "severity: high\nunknownField: 1")]
    [InlineData("severity: high", "")]
    [InlineData("outcome: attempted", "outcome: confirmed")]
    public void Refuses_a_rule_with_a_mistake(string original, string replacement) =>
        Assert.Throws<InvalidRuleException>(() => RuleParser.Parse(Valid.Replace(original, replacement, StringComparison.Ordinal)));

    [Fact]
    public void Refuses_text_that_is_not_yaml() =>
        Assert.Throws<InvalidRuleException>(() => RuleParser.Parse("{{{"));
}
