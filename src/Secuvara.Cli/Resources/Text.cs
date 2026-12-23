using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Secuvara.Cli.Resources;

/// <summary>Texts in the language of the current user.</summary>
internal static class Text
{
    public static string JsonOptionDescription => Get();

    public static string LastSeenFormat => Get();

    public static string PermissionDenied => Get();

    public static string RootDescription => Get();

    public static string Sensor => Get();

    public static string SensorConnected => Get();

    public static string SensorLost => Get();

    public static string SensorNeverConnected => Get();

    public static string Server => Get();

    public static string ServerRunning => Get();

    public static string ServerUnreachable => Get();

    public static string SinceFormat => Get();

    public static string StatusDescription => Get();

    public static string Unknown => Get();

    public static string UsageHint => Get();

    internal static ResourceManager Resources { get; } = new(typeof(Text));

    public static string Since(string time) => string.Format(CultureInfo.CurrentCulture, SinceFormat, time);

    public static string LastSeen(string time) => string.Format(CultureInfo.CurrentCulture, LastSeenFormat, time);

    private static string Get([CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new MissingManifestResourceException($"There is no text named '{name}'.");
}
