using Secuvara.Application.Incidents;
using Secuvara.Application.Trends;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Testing;
using Secuvara.Infrastructure.Rules;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests;

public sealed class TrendReportTests
{
    private static readonly DateOnly s_today = DateOnly.FromDateTime(Start.UtcDateTime);

    private static readonly IReadOnlyList<DetectionRule> s_rules = BuiltInRules.Load();

    [Fact]
    public void Every_day_is_listed_even_without_incidents()
    {
        var report = Sum(7, Summary(Attack(daysAgo: 0)), Summary(Attack(daysAgo: 6)));

        Assert.Equal(Enumerable.Range(-6, 7).Select(s_today.AddDays), report.Days.Select(day => day.Date));
        Assert.Equal([1, 0, 0, 0, 0, 0, 1], report.Days.Select(day => day.Outside));
    }

    [Fact]
    public void Incidents_of_the_period_before_are_only_compared()
    {
        var report = Sum(
            7, Summary(Attack(daysAgo: 6)), Summary(Attack(daysAgo: 7)), Summary(Attack(daysAgo: 13)), Summary(Attack(daysAgo: 14)));

        Assert.Equal(1, report.Incidents);
        Assert.Equal(2, report.PreviousIncidents);
    }

    [Fact]
    public void Traces_inside_are_told_apart_from_attempts()
    {
        var report = Sum(7, Summary(Attack(0)), Summary(Upload(0)));

        Assert.Equal(1, report.Inside);
        Assert.Equal((1, 1), (report.Days[^1].Inside, report.Days[^1].Outside));
        Assert.Equal(1, report.Stages[AttackStage.AccessAttempt]);
        Assert.Equal(1, report.Stages[AttackStage.Access]);
    }

    [Fact]
    public void Authorized_tests_are_counted_apart()
    {
        var test = new Pentest
        {
            Name = "test",
            StartsAtUtc = Start,
            EndsAtUtc = Start,
            Sources = [Attacker],
            AuthorizedBy = "anna",
        };

        var report = Sum(7, Summary(Attack(0), test));

        Assert.Equal((0, 1), (report.Incidents, report.AuthorizedTests));
        Assert.Empty(report.Sources);
        Assert.All(report.Days, day => Assert.Equal(0, day.Outside + day.Inside));
    }

    [Fact]
    public void Days_are_those_of_the_reader()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("far", TimeSpan.FromHours(-13), "far", "far");

        var report = TrendReport.Create([Summary(Attack(0))], 7, s_today, zone);

        Assert.Equal(1, report.Days[^2].Outside);
    }

    [Fact]
    public void The_most_frequent_come_first_and_lists_are_short()
    {
        var incidents = Enumerable.Range(1, 8).Select(i => Summary(Attack(0, $"203.0.113.{i}")))
            .Append(Summary(Attack(1, "203.0.113.8")));

        var report = Sum(7, [.. incidents]);

        Assert.Equal(5, report.Sources.Count);
        Assert.Equal(new NamedCount("203.0.113.8", 2), report.Sources[0]);
        Assert.Equal(8, report.SourceCount);
        Assert.Equal(new NamedCount("WEB-003", 9), Assert.Single(report.Rules));
        Assert.Equal(new NamedCount("server-1", 9), Assert.Single(report.Hosts));
    }

    private static TrendReport Sum(int days, params IncidentSummary[] found) =>
        TrendReport.Create(found, days, s_today, TimeZoneInfo.Utc);

    private static IncidentSummary Summary(Incident incident, Pentest? pentest = null) =>
        new(incident, [incident.Stage == AttackStage.Access ? "HOST-005" : "WEB-003"], pentest);

    private static Incident Attack(int daysAgo, string ip = Attacker) =>
        Open(Create(EventTypes.WebInjection, -daysAgo * 86400, ip));

    private static Incident Upload(int daysAgo) =>
        Open(Create(EventTypes.ScriptUploaded, -daysAgo * 86400) with { File = "/var/www/uploads/x.php" });

    private static Incident Open(SecurityEvent securityEvent) =>
        Incident.Open(1, Assert.Single(new DetectionEngine(s_rules).Process(securityEvent)).Alert);
}
