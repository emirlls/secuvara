namespace Secuvara.Sensor.Parsing;

/// <summary>Finds new services in the system log of Windows.</summary>
public static class WindowsServiceEventParser
{
    public const int ServiceInstalled = 7045;

    /// <param name="xml">The record.</param>
    /// <param name="findAccount">Finds the name for the number (SID) of a person, or null for the system.</param>
    /// <param name="ownDirectory">Where Secuvara is installed. Its own updates are not worth an alert.</param>
    public static CollectedEvent? Parse(string xml, Func<string, string?> findAccount, string? ownDirectory = null)
    {
        var record = WindowsEventRecord.Parse(xml);

        if (record.Id != ServiceInstalled || record.Find("ImagePath") is not { } path || IsOrdinary(path, ownDirectory))
        {
            return null;
        }

        var name = record.Find("ServiceName");
        return new CollectedEvent(
            CollectedEventTypes.ServiceAdded,
            record.TimeUtc,
            record.Reference("System"),
            SourceIp: null,
            record.UserId is { } sid ? findAccount(sid) : null,
            $"Service={name} Account={record.Find("AccountName")} Command={CommandText.Mask(path)}")
        {
            Target = name,
        };
    }

    // The type of the service is written in the language of Windows, so the path has to do.
    private static bool IsOrdinary(string path, string? ownDirectory)
    {
        var program = path.TrimStart('"');

        return program.EndsWith(".sys", StringComparison.OrdinalIgnoreCase)
            // Only Windows itself can write here. Every update of an app installs its service again.
            || IsBelow(@"C:\Program Files\WindowsApps\")
            || (ownDirectory is not null && IsBelow(ownDirectory));

        bool IsBelow(string folder) => program.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && !program.Contains("..", StringComparison.Ordinal);
    }
}
