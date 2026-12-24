using Microsoft.Extensions.Time.Testing;
using Secuvara.Domain.Events;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class AuthLogParserTests
{
    private const string Failure = "Failed password for root from 203.0.113.7 port 4711 ssh2";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero));
    private readonly AuthLogParser _parser;

    public AuthLogParserTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(3), "test", "test"));
        _parser = new AuthLogParser(_time);
    }

    [Theory]
    [InlineData("Jan  2 14:23:15 web-1 sshd[123]: ", "2026-01-02T11:23:15Z")]
    [InlineData("Dec 31 23:59:59 web-1 sshd[123]: ", "2025-12-31T20:59:59Z")]
    [InlineData("2026-01-02T14:23:15.5+03:00 web-1 sshd-session[123]: ", "2026-01-02T11:23:15.5Z")]
    [InlineData("2026-01-02T11:23:15Z web-1 sshd: ", "2026-01-02T11:23:15Z")]
    public void Reads_a_failed_login_in_both_time_formats(string start, string time)
    {
        var collected = _parser.Parse(start + Failure, "ref")!;

        Assert.Equal(EventTypes.AuthenticationFailure, collected.Type);
        Assert.Equal(("root", "203.0.113.7"), (collected.User, collected.SourceIp));
        Assert.Equal(DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture), collected.OccurredAtUtc);
        Assert.Equal($"sshd: {Failure}", collected.Excerpt);
    }

    [Fact]
    public void The_29th_of_February_belongs_to_a_leap_year()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2028, 3, 1, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(2028, new AuthLogParser(time).Parse($"Feb 29 14:23:15 web-1 sshd[1]: {Failure}", "ref")!.OccurredAtUtc.Year);
        Assert.Null(_parser.Parse($"Feb 29 14:23:15 web-1 sshd[1]: {Failure}", "ref"));
    }

    // rsyslog on Ubuntu shortens the log this way.
    [Fact]
    public void Repeated_messages_are_counted()
    {
        var events = _parser.ParseAll($"Jan  2 14:23:15 web-1 sshd[1]: message repeated 3 times: [ {Failure}]", "ref");

        Assert.Equal(["ref", "ref-2", "ref-3"], events.Select(e => e.SourceRef));
        Assert.All(events, e => Assert.Equal("203.0.113.7", e.SourceIp));
    }

    [Theory]
    [InlineData("0", 1)]
    [InlineData("99999999999999999999", 100)]
    public void Impossible_numbers_of_repetitions_are_limited(string number, int count) => Assert.Equal(
        count, _parser.ParseAll($"Jan  2 14:23:15 web-1 sshd[1]: message repeated {number} times: [ {Failure}]", "ref").Count);

    [Fact]
    public void Reads_a_new_administrator()
    {
        var added = _parser.Parse("Jan  2 14:23:15 web-1 gpasswd[1]: user mallory added by anna to group sudo", "ref")!;

        Assert.Equal(EventTypes.AdministratorAdded, added.Type);
        Assert.Equal(("mallory", "anna"), (added.Target, added.User));
    }

    [Theory]
    [InlineData("Jan  2 14:23:15 web-1 CRON[1]: pam_unix(cron:session): session opened for user root")]
    [InlineData($"Jan  2 14:23:15 web-1 mallory[1]: {Failure}")]
    [InlineData($"Jan  2 14:23:15 web-1 mallory: sshd[1]: {Failure}")]
    public void Ignores_other_programs(string line)
    {
        Assert.Null(_parser.Parse(line, "ref"));
        Assert.True(_parser.IsIrrelevant(line));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<38>1 something else")]
    [InlineData($"Foo 99 14:23:15 web-1 sshd[1]: {Failure}")]
    [InlineData($"2026-99-99T14:23:15Z web-1 sshd[1]: {Failure}")]
    public void Knows_when_the_format_is_a_different_one(string line)
    {
        Assert.Null(_parser.Parse(line, "ref"));
        Assert.False(_parser.IsIrrelevant(line));
    }
}
