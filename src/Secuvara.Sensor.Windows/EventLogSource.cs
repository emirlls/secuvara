using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Windows;

/// <summary>Polls a Windows event log. Its position is the number of the last record it looked at.</summary>
internal sealed partial class EventLogSource(
    string name, string logName, string query, Func<string, CollectedEvent?> parse, ILogger<EventLogSource> logger) : ILogSource
{
    private const int MaxBatchSize = 200;

    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_positionInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Failed logons, a cleared log, new members of groups, and successful logons that came over the network. The last
    /// ones are narrowed down here because a domain controller writes a great many of them.
    /// </summary>
    public static string SecurityQuery { get; } =
        $"*[System[EventID={WindowsSecurityEventParser.LogonFailed} or EventID={WindowsSecurityEventParser.LogCleared}"
        + $" or EventID={WindowsSecurityEventParser.GlobalGroupMemberAdded}"
        + $" or EventID={WindowsSecurityEventParser.LocalGroupMemberAdded}"
        + $" or EventID={WindowsSecurityEventParser.UniversalGroupMemberAdded}]]"
        + $" or *[System[EventID={WindowsSecurityEventParser.LogonSucceeded}]"
        + " and EventData[Data[@Name='LogonType']='3' or Data[@Name='LogonType']='8' or Data[@Name='LogonType']='10']]";

    public static string ServiceQuery { get; } =
        $"*[System[Provider[@Name='Service Control Manager'] and EventID={WindowsServiceEventParser.ServiceInstalled}]]";

    public static string ProcessQuery { get; } = $"*[System[EventID={WindowsProcessEventParser.ProcessCreated}]]";

    public static string DefenderQuery { get; } =
        $"*[System[EventID={WindowsDefenderEventParser.ThreatDetected}"
        + $" or EventID={WindowsDefenderEventParser.RealtimeProtectionDisabled}]]";

    public static string PowerShellQuery { get; } =
        $"*[System[EventID={WindowsPowerShellEventParser.ScriptBlockLogged}]]";

    /// <summary>Started programs, connections that a program on this machine opened, and access to the memory of others.</summary>
    public static string SysmonQuery { get; } =
        $"*[System[EventID={WindowsSysmonEventParser.ProcessCreated} or EventID={WindowsSysmonEventParser.ProcessOpened}]]"
        + $" or *[System[EventID={WindowsSysmonEventParser.ConnectionOpened}]"
        + " and EventData[Data[@Name='Initiated']='true']]";

    public string Name => name;

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var last = position is null ? Read(FindEnd) : long.Parse(position, CultureInfo.InvariantCulture);
        yield return Batch([], Read(() => EnsureReadable(last)));
        var lastYield = Stopwatch.GetTimestamp();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var from = last;
            (var events, last, var isComplete) = Read(() => ReadAfter(from));

            // Confirming a position costs a write on the server, so without events it is done rarely.
            if (events.Count > 0 || Stopwatch.GetElapsedTime(lastYield) > s_positionInterval)
            {
                yield return Batch(events, last);
                lastYield = Stopwatch.GetTimestamp();
            }

            if (isComplete)
            {
                await Task.Delay(s_pollInterval, cancellationToken);
            }
        }
    }

    private static LogBatch Batch(IReadOnlyList<CollectedEvent> events, long position) =>
        new(events, position.ToString(CultureInfo.InvariantCulture));

    private (IReadOnlyList<CollectedEvent> Events, long Last, bool IsComplete) ReadAfter(long position)
    {
        // Everything up to the end is covered by this read, also the records the query leaves out.
        // Continuing after the end keeps Windows from filtering the same records again every time.
        var end = FindEnd();

        if (end == position)
        {
            return ([], end, true);
        }

        // Record numbers start over when the log file is replaced.
        using var reader = OpenAfter(end < position ? 0 : position);
        List<CollectedEvent> events = [];
        var last = 0L;

        for (var i = 0; i < MaxBatchSize; i++)
        {
            using var record = reader.ReadEvent();

            if (record is null)
            {
                return (events, Math.Max(end, last), true);
            }

            last = record.RecordId!.Value;

            if (Parse(record) is { } collected)
            {
                events.Add(collected);
            }
        }

        return (events, last, false);
    }

    private EventLogReader OpenAfter(long position)
    {
        var bookmark = new EventBookmark(
            $"<BookmarkList><Bookmark Channel='{logName}' RecordId='{position}' IsCurrent='true'/></BookmarkList>");

        return new EventLogReader(new EventLogQuery(logName, PathType.LogName, query), bookmark);
    }

    // One record that cannot be understood must not keep the sensor from reading the next ones.
    private CollectedEvent? Parse(EventRecord record)
    {
        try
        {
            return parse(record.ToXml());
        }
        catch (Exception exception) when (exception is XmlException or FormatException)
        {
            LogUnreadableRecord(record.RecordId, logName, exception);
            return null;
        }
    }

    /// <summary>Returns the number of the newest record, or zero when the log is empty.</summary>
    private long FindEnd()
    {
        using var reader = new EventLogReader(
            new EventLogQuery(logName, PathType.LogName, "*") { ReverseDirection = true });
        using var last = reader.ReadEvent();

        return last?.RecordId ?? 0;
    }

    private long EnsureReadable(long position)
    {
        FindEnd();
        return position;
    }

    private T Read<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new LogSourceException(
                SourceState.PermissionDenied, $"No permission to read the {logName} log.", exception);
        }
        catch (EventLogNotFoundException exception)
        {
            throw new LogSourceException(SourceState.NotFound, $"There is no {logName} log.", exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Record {RecordId} of {Log} could not be understood.")]
    private partial void LogUnreadableRecord(long? recordId, string log, Exception exception);
}
