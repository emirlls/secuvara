namespace Secuvara.Sensor.Parsing;

/// <summary>Finds command lines that a web server started in the security log of Windows.</summary>
public static class WindowsProcessEventParser
{
    public const int ProcessCreated = 4688;

    private static readonly string[] s_webServers =
        ["w3wp.exe", "httpd.exe", "nginx.exe", "php-cgi.exe", "tomcat9.exe", "tomcat10.exe", "tomcat11.exe"];

    private static readonly string[] s_shells =
    [
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe", "certutil.exe",
        "bitsadmin.exe", "whoami.exe", "net.exe",
    ];

    public static CollectedEvent? Parse(string xml)
    {
        var record = WindowsEventRecord.Parse(xml);

        if (record.Id != ProcessCreated
            || record.Find("NewProcessName") is not { } program
            || record.Find("ParentProcessName") is not { } parent
            || !IsOneOf(s_webServers, parent)
            || !IsOneOf(s_shells, program))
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

    private static bool IsOneOf(string[] names, string path) =>
        names.Contains(path[(path.LastIndexOf('\\') + 1)..], StringComparer.OrdinalIgnoreCase);
}
