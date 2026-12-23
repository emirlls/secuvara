using System.Text.RegularExpressions;

namespace Secuvara.Sensor.Parsing;

/// <summary>Hides what must not leave the machine it was written on, not even in a mail to its owner.</summary>
internal static partial class CommandText
{
    private const string Replacement = "$1***";

    public static string Mask(string command) =>
        Url().Replace(User().Replace(Named().Replace(command, Replacement), Replacement), "$1***@");

    // password=x, --token x, API_KEY=x
    [GeneratedRegex(@"((?:password|passwd|pwd|secret|token|api[_-]?key)\w*(?:\s*[=:]\s*|\s+))[^\s;|&]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Named();

    // curl -u name:password
    [GeneratedRegex(@"(\s-u\s+)\S+:\S+", RegexOptions.NonBacktracking)]
    private static partial Regex User();

    [GeneratedRegex(@"(://)[^\s/@]+:[^\s/@]+@", RegexOptions.NonBacktracking)]
    private static partial Regex Url();
}
