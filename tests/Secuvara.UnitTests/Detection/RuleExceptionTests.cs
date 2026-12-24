using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Detection;

public sealed class RuleExceptionTests
{
    private const string RuleId = "WEB-004";

    [Theory]
    [InlineData("203.0.113.7/32", true)]
    [InlineData("203.0.113.0/24", true)]
    [InlineData("198.51.100.0/24", false)]
    [InlineData("2001:db8::/64", false)]
    public void An_address_or_network_is_excepted(string source, bool isCovered) =>
        Assert.Equal(isCovered, Covers(new() { Source = source }, Web("/a")));

    [Theory]
    [InlineData("backup", "backup", true)]
    [InlineData("backup", "CORP\\Backup", true)]
    [InlineData("CORP\\backup", "corp\\backup", true)]
    [InlineData("CORP\\backup", "OTHER\\backup", false)]
    [InlineData("backup", "backup2", false)]
    public void A_user_is_excepted_with_or_without_the_domain(string excepted, string user, bool isCovered) =>
        Assert.Equal(isCovered, Covers(new() { User = excepted }, Failure(0, user: user)));

    [Theory]
    [InlineData("/health", "/health", true)]
    [InlineData("/health", "/health/more", false)]
    [InlineData("/img/*", "/img/a.png", true)]
    [InlineData("/img/*", "/images/a.png", false)]
    [InlineData("/my files/*", "/my%20files/a", true)]
    public void A_path_is_excepted_exactly_or_by_its_beginning(string excepted, string path, bool isCovered) =>
        Assert.Equal(isCovered, Covers(new() { Target = excepted }, Web(path)));

    [Theory]
    [InlineData("/img/../../etc/passwd")]
    [InlineData("/img/%2e%2e/%2e%2e/etc/passwd")]
    [InlineData("/img/..\\..\\secret")]
    public void Nobody_leaves_an_excepted_folder_unnoticed(string path) =>
        Assert.False(Covers(new() { Target = "/img/*" }, Web(path)));

    [Fact]
    public void The_file_counts_when_an_event_is_about_one()
    {
        var uploaded = Create(EventTypes.ScriptUploaded, 0, target: "a.php") with { File = "/var/www/uploads/a.php" };

        Assert.True(Covers(new() { Target = "/var/www/uploads/*" }, uploaded));
        Assert.False(Covers(new() { Target = "a.php" }, uploaded));
    }

    [Fact]
    public void Everything_that_is_given_has_to_match()
    {
        var exception = new Values { Source = "203.0.113.7/32", User = "backup" };

        Assert.True(Covers(exception, Failure(0, user: "backup")));
        Assert.False(Covers(exception, Failure(0, user: "root")));
        Assert.False(Covers(exception, Failure(0, ip: "198.51.100.1", user: "backup")));
    }

    [Fact]
    public void What_an_event_does_not_say_is_not_excepted()
    {
        Assert.False(Covers(new() { Source = "203.0.113.0/24" }, Failure(0, ip: null)));
        Assert.False(Covers(new() { User = "backup" }, Failure(0, user: null)));
        Assert.False(Covers(new() { Target = "/a" }, Failure(0)));
        Assert.False(Covers(new(), Failure(0)));
    }

    [Fact]
    public void An_exception_ends()
    {
        var exception = new Values { Source = "203.0.113.7/32", ExpiresAtUtc = Start.AddSeconds(10) };

        Assert.True(Covers(exception, Web("/a", second: 9)));
        Assert.False(Covers(exception, Web("/a", second: 10)));
    }

    [Fact]
    public void An_exception_is_for_one_rule_only()
    {
        var engine = new DetectionEngine(
            [Match("WEB-004"), Match("WEB-005")], [Except(new() { Source = "203.0.113.7/32" })]);

        Assert.Equal("WEB-005", Assert.Single(engine.Process(Web("/a"))).Alert.RuleId);
    }

    [Fact]
    public void Excepted_events_do_not_count_towards_a_threshold()
    {
        var rule = Match(RuleId) with
        {
            Condition = new ThresholdCondition(EventTypes.AuthenticationFailure, 3, TimeSpan.FromMinutes(1), null),
        };
        var engine = new DetectionEngine([rule], [Except(new() { User = "backup" })]);

        Assert.Empty(engine.Process(Failure(0)));
        Assert.Empty(engine.Process(Failure(1, user: "backup")));
        Assert.Empty(engine.Process(Failure(2)));
        Assert.Single(engine.Process(Failure(3)));
    }

    [Fact]
    public void A_threshold_can_be_changed_but_not_added()
    {
        var counting = Match(RuleId) with
        {
            Condition = new SequenceCondition(
                EventTypes.AuthenticationFailure, 10, EventTypes.AuthenticationSuccess, TimeSpan.FromMinutes(10)),
        };

        Assert.Equal(new RuleThreshold(10, 10), counting.Condition.Threshold);
        Assert.Equal(new RuleThreshold(20, 5), counting.WithThreshold(new(20, 5)).Condition.Threshold);
        Assert.Null(Match(RuleId).Condition.Threshold);
        Assert.Null(Match(RuleId).WithThreshold(new(20, 5)).Condition.Threshold);
    }

    private static bool Covers(Values values, SecurityEvent securityEvent)
    {
        var rule = Match(RuleId) with { Condition = new MatchCondition(securityEvent.Type), GroupBy = RuleGrouping.Host };
        return new DetectionEngine([rule], [Except(values)]).Process(securityEvent).Count == 0;
    }

    private static SecurityEvent Web(string path, double second = 0) =>
        Create(EventTypes.WebTraversal, second, Attacker, target: path);

    private static RuleException Except(Values values) => new()
    {
        Id = 1,
        RuleId = RuleId,
        Source = values.Source,
        User = values.User,
        Target = values.Target,
        Reason = "Known",
        CreatedBy = "admin",
        CreatedAtUtc = Start,
        ExpiresAtUtc = values.ExpiresAtUtc,
    };

    private static DetectionRule Match(string id) => new()
    {
        Id = id,
        Version = 1,
        Severity = Severity.Medium,
        Confidence = Confidence.Medium,
        Stage = AttackStage.AccessAttempt,
        Outcome = AttackOutcome.Attempted,
        GroupBy = RuleGrouping.Source,
        Cooldown = TimeSpan.FromMinutes(30),
        Condition = new MatchCondition(EventTypes.WebTraversal),
    };

    private sealed record Values
    {
        public string? Source { get; init; }

        public string? User { get; init; }

        public string? Target { get; init; }

        public DateTimeOffset? ExpiresAtUtc { get; init; }
    }
}
