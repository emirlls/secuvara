using Secuvara.Domain.Events;
using Secuvara.Domain.Testing;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Testing;

public sealed class SelfTestTests
{
    private const string Mark = "secuvara-selftest-0123456789abcdef";

    private readonly SelfTest _test = SelfTest.Start(Mark, "cli:anna", Start);

    [Theory]
    [InlineData(null)]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void Recognizes_its_own_traces(string? ip)
    {
        Assert.True(_test.Owns(Failure(1, ip, Mark)));
        Assert.True(_test.Owns(Failure(1, ip, $"SERVER\\{Mark.ToUpperInvariant()}")));
        Assert.True(_test.Owns(Create(EventTypes.WebInjection, 1, ip, target: $"/{Mark}")));
    }

    [Fact]
    public void An_attack_cannot_hide_behind_a_test()
    {
        Assert.False(_test.Owns(Failure(1, Attacker, Mark)));
        Assert.False(_test.Owns(Failure(1, "127.0.0.1", "secuvara-selftest-")));
        Assert.False(_test.Owns(Failure(1, "127.0.0.1", null)));
        Assert.False(_test.Owns(Failure(301, "127.0.0.1", Mark)));
        Assert.False(_test.Owns(Failure(-61, "127.0.0.1", Mark)));
    }

    [Fact]
    public void Says_what_was_noticed()
    {
        _test.Record(SelfTestKind.Website, TraceState.Left);
        _test.Notice(Create(EventTypes.WebInjection, 4, "127.0.0.1", target: $"/{Mark}"), ["WEB-003"]);
        _test.Notice(Create(EventTypes.WebMissing, 5, "127.0.0.1", target: $"/{Mark}"), []);

        var check = _test.Checks.Single(c => c.Kind == SelfTestKind.Website);
        Assert.Equal(SelfTestOutcome.Noticed, _test.OutcomeOf(check, Start.AddSeconds(9)));
        Assert.Equal(["WEB-003"], check.RuleIds);
        Assert.Equal("test", check.Source);
        Assert.Equal(Start.AddSeconds(4), check.NoticedAtUtc);
    }

    [Theory]
    [InlineData(TraceState.Left, 10, SelfTestOutcome.Waiting)]
    [InlineData(TraceState.Left, 300, SelfTestOutcome.Missed)]
    [InlineData(TraceState.Unknown, 10, SelfTestOutcome.Waiting)]
    [InlineData(TraceState.Unknown, 300, SelfTestOutcome.Failed)]
    [InlineData(TraceState.NothingToTest, 10, SelfTestOutcome.NothingToTest)]
    [InlineData(TraceState.Failed, 10, SelfTestOutcome.Failed)]
    public void Does_not_blame_Secuvara_for_a_trace_that_was_never_left(
        TraceState trace, int seconds, SelfTestOutcome expected)
    {
        _test.Record(SelfTestKind.Login, trace);

        var check = _test.Checks.Single(c => c.Kind == SelfTestKind.Login);
        Assert.Equal(expected, _test.OutcomeOf(check, Start.AddSeconds(seconds)));
    }
}
