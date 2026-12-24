namespace Secuvara.Contracts.Startup;

/// <summary>
/// The section "sensor" of <c>secuvara.json</c>. The sensor may read every file, so the server
/// must not be able to change where it looks.
/// </summary>
public sealed class SensorOptions
{
    public WebLogOptions WebLogs { get; init; } = new();

    /// <summary>The folders of the websites. The usual places apply when this is null.</summary>
    public string[]? WebFolders { get; init; }

    internal string? FindInvalidPath() => WebLogs.FindInvalidPath()
        ?? WebFolders?.FirstOrDefault(folder => !Path.IsPathFullyQualified(folder));
}

/// <summary>
/// Where web servers write their access logs. Every part of a path may contain an asterisk. The
/// usual places apply to whatever is null.
/// </summary>
public sealed class WebLogOptions
{
    public static IReadOnlyList<string> DefaultNginx { get; } = ["/var/log/nginx/*access*log"];

    public static IReadOnlyList<string> DefaultApache { get; } =
        ["/var/log/apache2/*access*log", "/var/log/httpd/*access*log"];

    public static IReadOnlyList<string> DefaultIis { get; } =
    [
        Path.Combine(
            Environment.ExpandEnvironmentVariables("%SystemDrive%\\"),
            "inetpub", "logs", "LogFiles", "W3SVC*", "u_ex*.log"),
    ];

    public string[]? Nginx { get; init; }

    public string[]? Apache { get; init; }

    public string[]? Iis { get; init; }

    internal string? FindInvalidPath() => new[] { Nginx, Apache, Iis }
        .SelectMany(paths => paths ?? [])
        .FirstOrDefault(path => !Path.IsPathFullyQualified(path) || Path.EndsInDirectorySeparator(path));
}
