using System.Text.RegularExpressions;
using Secuvara.Domain.Events;

namespace Secuvara.Domain.Web;

/// <summary>
/// Decides what is remarkable about a web request. Most requests are not remarkable at all and
/// do not have to be stored.
/// </summary>
public static class WebRequestClassifier
{
    // Attackers choose the text, so the time must not depend on how nasty it is.
    private const RegexOptions Options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

    /// <summary>Names that well-known scanners send unless somebody changes them.</summary>
    private static readonly string[] s_scanners =
    [
        "acunetix", "arachni", "dirbuster", "dirsearch", "feroxbuster", "fuzz faster u fool", "gobuster",
        "joomscan", "masscan", "nessus", "nikto", "nmap scripting engine", "nuclei", "openvas", "owasp zap",
        "sqlmap", "w3af", "wfuzz", "whatweb", "wpscan", "zgrab",
    ];

    private static readonly Regex s_injection = new(
        string.Join('|',
        [
            // 1 union select user,password from users
            @"\bunion\s+(all\s+|distinct\s+)?select\s+(\d|\*|@@|\(|'|null\b|[\w.]+\s*[,(]|[\w.\s]+\sfrom\s)",
            // ' or '1'='1
            @"['"")\d]\s*\b(or|and|xor)\s+\(*['""]?\w+['""]?\s*(=|<|>|like\s)",
            // ' order by 10--, which finds out how many columns there are
            @"['"")\d]\s*\border\s+by\s+\d+\s*(--|\#)",
            // ;drop table users
            @";\s*(drop|alter|truncate|create)\s+(table|database)\b",
            @";\s*(insert\s+into|delete\s+from|update\s+\w+\s+set|exec(ute)?|declare\s+@\w+|shutdown)\b",
            // Answers that take long, or errors that contain data
            @"\b(sleep|pg_sleep|benchmark|extractvalue|updatexml)\s*\(\s*[\d(]",
            @"\bwaitfor\s+delay\b",
            @"\bfrom\s+(information_schema|sqlite_master|sysobjects|mysql\.user)\b",
            @"\bxp_cmdshell\b",
        ]),
        Options);

    // A single step up is common in harmless parameters, for example to return to a page.
    private static readonly Regex s_traversal = new(
        @"(\.\./){2}|(^|/)etc/(passwd|shadow)\b|(^|/)proc/self/|\bwindows/(win\.ini|system32/)"
        // Makes PHP print the source of a page instead of running it
        + @"|\bphp://(filter|input)\b",
        Options);

    private static readonly Regex s_sensitiveFile = new(
        @"^(\.env(\..+)?|\.git|\.svn|\.hg|\.aws|\.ssh|\.htpasswd|id_rsa|id_ed25519|wp-config\.php[.~].*|wp-config\.(bak|old|txt))$",
        Options);

    /// <summary>Templates without secrets, which many projects publish on purpose.</summary>
    private static readonly string[] s_harmlessFiles = [".env.example", ".env.sample", ".env.dist", ".env.template"];

    /// <summary>Returns the types of the events that the request is worth, which is usually none.</summary>
    public static IReadOnlyList<string> Classify(WebRequest request)
    {
        List<string> types = [];
        var path = UrlText.Decode(request.Path);
        var values = request.Parameters.Select(parameter => DecodeValue(parameter.Value)).ToList();
        var segments = path.Replace('\\', '/').Split('/');

        if (request.UserAgent is { } userAgent
            && s_scanners.Any(name => userAgent.Contains(name, StringComparison.OrdinalIgnoreCase)))
        {
            types.Add(EventTypes.WebScanner);
        }

        if (request.Status is 404 or 410)
        {
            types.Add(EventTypes.WebMissing);
        }

        if (IsInjection(path) || values.Any(IsInjection))
        {
            types.Add(EventTypes.WebInjection);
        }

        // Browsers resolve ".." themselves, so it never reaches a server by accident.
        if (segments.Any(segment => segment.Split(';')[0] == "..") || values.Any(IsTraversal))
        {
            types.Add(EventTypes.WebTraversal);
        }

        if (request.Status is 200 or 206 && segments.Any(IsSensitiveFile))
        {
            types.Add(EventTypes.WebExposure);
        }

        if (request.Status is >= 200 and < 400 && UploadedScript.FindName(path) is not null)
        {
            types.Add(EventTypes.WebUploadedScript);
        }

        return types;
    }

    /// <summary>Whether the value of a parameter is an attack by itself.</summary>
    internal static bool IsAttack(string value)
    {
        var decoded = DecodeValue(value);
        return IsInjection(decoded) || IsTraversal(decoded);
    }

    private static string DecodeValue(string value) => UrlText.Decode(value.Replace('+', ' '));

    private static bool IsInjection(string text) => s_injection.IsMatch(UrlText.WithoutComments(text));

    private static bool IsTraversal(string text) => s_traversal.IsMatch(text.Replace('\\', '/'));

    private static bool IsSensitiveFile(string name) =>
        s_sensitiveFile.IsMatch(name) && !s_harmlessFiles.Contains(name);
}
