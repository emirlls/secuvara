namespace Secuvara.Sensor.Parsing;

/// <summary>Knows which programs have no reason to start which others.</summary>
internal static class WindowsPrograms
{
    private static readonly string[] s_webServers =
        ["w3wp.exe", "httpd.exe", "nginx.exe", "php-cgi.exe", "tomcat9.exe", "tomcat10.exe", "tomcat11.exe"];

    private static readonly string[] s_shells =
    [
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe", "certutil.exe",
        "bitsadmin.exe", "whoami.exe", "net.exe",
    ];

    private static readonly string[] s_office =
        ["winword.exe", "excel.exe", "powerpnt.exe", "outlook.exe", "onenote.exe", "mspub.exe", "msaccess.exe"];

    public static bool IsShellOfWebServer(string parent, string program) =>
        IsOneOf(s_webServers, parent) && IsOneOf(s_shells, program);

    /// <summary>Whether a document started a command line. This is what macros of attackers do.</summary>
    public static bool IsShellOfDocument(string parent, string program) =>
        IsOneOf(s_office, parent) && IsOneOf(s_shells, program);

    /// <summary>Returns the name of the file without its folder.</summary>
    public static string NameOf(string path) => path[(path.LastIndexOf('\\') + 1)..];

    private static bool IsOneOf(string[] names, string path) =>
        names.Contains(NameOf(path), StringComparer.OrdinalIgnoreCase);
}
