using Secuvara.Domain.Notifications;

namespace Secuvara.UnitTests.Notifications;

public sealed class DigestScheduleTests
{
    private const int Hour = 8;

    private static readonly TimeZoneInfo s_istanbul =
        TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(3), "test", "test");

    // 2026-01-05 is a Monday. 08:00 in the test zone is 05:00 UTC.
    [Fact]
    public void Is_not_due_twice_for_the_same_day()
    {
        Assert.Null(Find(DigestFrequency.Daily, until: Utc(6, 5), now: Utc(7, 4, 59)));
        Assert.Equal(new ReportPeriod(Utc(6, 5), Utc(7, 5)), Find(DigestFrequency.Daily, until: Utc(6, 5), now: Utc(7, 5)));
    }

    [Fact]
    public void Weekly_digests_are_due_on_monday()
    {
        Assert.Null(Find(DigestFrequency.Weekly, until: Utc(5, 5), now: Utc(11, 23)));
        Assert.Equal(new ReportPeriod(Utc(5, 5), Utc(12, 5)), Find(DigestFrequency.Weekly, until: Utc(5, 5), now: Utc(12, 6)));
    }

    [Fact]
    public void The_first_digest_covers_a_full_period() =>
        Assert.Equal(new ReportPeriod(Utc(6, 5), Utc(7, 5)), Find(DigestFrequency.Daily, until: Utc(7, 2), now: Utc(7, 6)));

    [Fact]
    public void After_a_pause_one_digest_covers_everything_since_the_last() =>
        Assert.Equal(new ReportPeriod(Utc(6, 5), Utc(10, 5)), Find(DigestFrequency.Daily, until: Utc(6, 5), now: Utc(10, 9)));

    [Fact]
    public void A_very_long_pause_is_not_covered_completely()
    {
        var period = Find(DigestFrequency.Daily, until: DateTimeOffset.UnixEpoch, now: Utc(10, 9))!;

        Assert.Equal(DigestSchedule.LongestPeriod, period.To - period.From);
    }

    [Fact]
    public void Is_never_due_when_not_wanted() =>
        Assert.Null(Find(DigestFrequency.Never, until: DateTimeOffset.UnixEpoch, now: Utc(10, 9)));

    [Fact]
    public void Works_when_the_clock_skips_the_hour()
    {
        var spring = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 8, 0, 0), 1, 7);
        var autumn = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 8, 0, 0), 10, 7);
        var zone = TimeZoneInfo.CreateCustomTimeZone("dst", TimeSpan.Zero, "dst", "dst", "dst", [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1), spring, autumn),
        ]);

        var period = DigestSchedule.FindDue(DigestFrequency.Daily, Hour, Utc(6, 8), Utc(7, 12), zone);

        Assert.Equal(Utc(7, 8), period!.To);
    }

    private static ReportPeriod? Find(DigestFrequency frequency, DateTimeOffset until, DateTimeOffset now) =>
        DigestSchedule.FindDue(frequency, Hour, until, now, s_istanbul);

    private static DateTimeOffset Utc(int day, int hour, int minute = 0) => new(2026, 1, day, hour, minute, 0, TimeSpan.Zero);
}
