using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Windows;

/// <summary>Reads the log of the remote desktop service around a point in time.</summary>
internal static class RemoteDesktopLog
{
    /// <summary>Returns null when the log is missing, turned off or does not know.</summary>
    public static string? FindAddress(DateTimeOffset time)
    {
        // The service writes a moment after the failed login. Old records do not have to wait.
        var wait = time + RemoteDesktopRecords.After - DateTimeOffset.UtcNow;

        if (wait > TimeSpan.Zero)
        {
            Thread.Sleep(wait < RemoteDesktopRecords.After ? wait : RemoteDesktopRecords.After);
        }

        try
        {
            return RemoteDesktopRecords.FindAddress(
                Read(time - RemoteDesktopRecords.Before, time + RemoteDesktopRecords.After), time);
        }
        catch (Exception exception) when (exception is EventLogException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static IReadOnlyList<string> Read(DateTimeOffset from, DateTimeOffset to)
    {
        var query =
            $"*[System[(EventID={RemoteDesktopRecords.Connected} or EventID={RemoteDesktopRecords.Refused})"
            + $" and TimeCreated[@SystemTime>='{Format(from)}' and @SystemTime<='{Format(to)}']]]";
        using var reader = new EventLogReader(
            new EventLogQuery(RemoteDesktopRecords.LogName, PathType.LogName, query));
        List<string> records = [];

        while (reader.ReadEvent() is { } record)
        {
            using (record)
            {
                records.Add(record.ToXml());
            }
        }

        return records;
    }

    private static string Format(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
}
