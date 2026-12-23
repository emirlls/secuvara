using System.Globalization;

namespace Secuvara.Cli;

/// <summary>The person at the command line.</summary>
internal static class Caller
{
    public static string Language => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    /// <summary>The name for the audit log. With sudo, the person behind it and not root.</summary>
    public static string SystemUser =>
        Environment.GetEnvironmentVariable("SUDO_USER") is { Length: > 0 } user ? user : Environment.UserName;
}
