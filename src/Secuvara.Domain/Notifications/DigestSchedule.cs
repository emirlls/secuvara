namespace Secuvara.Domain.Notifications;

/// <summary>Decides when a digest is due and what it covers.</summary>
public static class DigestSchedule
{
    /// <summary>Limits what a digest covers when none could be created for a long time.</summary>
    public static readonly TimeSpan LongestPeriod = TimeSpan.FromDays(31);

    private const DayOfWeek WeeklyOn = DayOfWeek.Monday;

    /// <summary>Returns what the next digest covers, or null when none is due.</summary>
    /// <param name="frequency">How often digests are wanted.</param>
    /// <param name="hour">The hour of the day, in the given time zone.</param>
    /// <param name="until">The end of what digests have covered so far.</param>
    /// <param name="now">The current time.</param>
    /// <param name="zone">The time zone of the server.</param>
    public static ReportPeriod? FindDue(
        DigestFrequency frequency, int hour, DateTimeOffset until, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (frequency == DigestFrequency.Never)
        {
            return null;
        }

        var day = TimeZoneInfo.ConvertTime(now, zone).Date;

        while (At(day, hour, zone) > now || (frequency == DigestFrequency.Weekly && day.DayOfWeek != WeeklyOn))
        {
            day = day.AddDays(-1);
        }

        var due = At(day, hour, zone);

        if (due <= until)
        {
            return null;
        }

        var usual = At(day.AddDays(frequency == DigestFrequency.Weekly ? -7 : -1), hour, zone);
        var from = until < usual ? until : usual;

        return new ReportPeriod(due - from > LongestPeriod ? due - LongestPeriod : from, due);
    }

    private static DateTimeOffset At(DateTime day, int hour, TimeZoneInfo zone)
    {
        var time = day.AddHours(hour);

        // Once a year the clock skips an hour.
        if (zone.IsInvalidTime(time))
        {
            time = time.AddHours(1);
        }

        return new DateTimeOffset(time, zone.GetUtcOffset(time)).ToUniversalTime();
    }
}

/// <summary>The time a report covers.</summary>
public sealed record ReportPeriod(DateTimeOffset From, DateTimeOffset To);
