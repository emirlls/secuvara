namespace Secuvara.Sensor.Parsing;

/// <summary>Finds command lines that a web server started in the security log of Windows.</summary>
public static class WindowsProcessEventParser
{
    public const int ProcessCreated = 4688;

    public static CollectedEvent? Parse(string xml)
    {
        var record = WindowsEventRecord.Parse(xml);

        if (record.Id != ProcessCreated
            || record.Find("NewProcessName") is not { } program
            || record.Find("ParentProcessName") is not { } parent
            || !WindowsPrograms.IsShellOfWebServer(parent, program))
        {
            return null;
        }

        // The command is only there when an administrator allowed Windows to log it.
        var command = record.Find("CommandLine") is { } line ? CommandText.Mask(line) : program;
        var user = record.FindPerson("SubjectUserName");

        return new CollectedEvent(
            CollectedEventTypes.WebServerShell,
            record.TimeUtc,
            record.Reference("Security"),
            SourceIp: null,
            user,
            $"Parent={parent} User={record.Find("SubjectUserName")} Command={command}")
        {
            Target = program,
        };
    }
}
