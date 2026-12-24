namespace Secuvara.Sensor.Parsing;

/// <summary>Finds command lines that abuse built-in programs, in the security log of Windows.</summary>
public static class WindowsCommandEventParser
{
    public const int ProcessCreated = 4688;

    public static CollectedEvent? Parse(string xml)
    {
        var record = WindowsEventRecord.Parse(xml);

        if (record.Id != ProcessCreated
            || record.Find("NewProcessName") is not { } program
            || record.Find("CommandLine") is not { } command
            || ExecutionIndicators.InCommand(command) is not { } indicator)
        {
            return null;
        }

        var name = program[(program.LastIndexOf('\\') + 1)..];

        return new CollectedEvent(
            CollectedEventTypes.SuspiciousCommand,
            record.TimeUtc,
            record.Reference("Security"),
            SourceIp: null,
            record.FindPerson("SubjectUserName"),
            $"Pattern={indicator} User={record.Find("SubjectUserName")} Command={CommandText.Mask(command)}")
        {
            Target = name,
        };
    }
}
