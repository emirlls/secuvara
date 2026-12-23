using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Secuvara.Cli.Resources;

/// <summary>Texts in the language of the current user.</summary>
internal static class Text
{
    public static string Advice => Get();

    public static string Confidence => Get();

    public static string ConfidenceHigh => Get();

    public static string ConfidenceLow => Get();

    public static string ConfidenceMedium => Get();

    public static string EvidenceFormat => Get();

    public static string Host => Get();

    public static string Incident => Get();

    public static string IncidentId => Get();

    public static string IncidentIdDescription => Get();

    public static string IncidentNotFoundFormat => Get();

    public static string IncidentsDescription => Get();

    public static string IncidentsListDescription => Get();

    public static string IncidentsShowDescription => Get();

    public static string InvalidLimitFormat => Get();

    public static string JsonOptionDescription => Get();

    public static string LastSeenFormat => Get();

    public static string LastSeenLabel => Get();

    public static string LimitOptionDescription => Get();

    public static string NoIncidents => Get();

    public static string Outcome => Get();

    public static string OutcomeAttempted => Get();

    public static string OutcomeConfirmed => Get();

    public static string OutcomeLikelySucceeded => Get();

    public static string Period => Get();

    public static string PermissionDenied => Get();

    public static string RootDescription => Get();

    public static string Sensor => Get();

    public static string SensorConnected => Get();

    public static string SensorLost => Get();

    public static string SensorNeverConnected => Get();

    public static string Server => Get();

    public static string ServerError => Get();

    public static string ServerRunning => Get();

    public static string ServerUnreachable => Get();

    public static string Severity => Get();

    public static string SeverityCritical => Get();

    public static string SeverityHigh => Get();

    public static string SeverityLow => Get();

    public static string SeverityMedium => Get();

    public static string SinceFormat => Get();

    public static string Source => Get();

    public static string SourceFailed => Get();

    public static string SourceNotFound => Get();

    public static string SourcePermissionDenied => Get();

    public static string SourceStarting => Get();

    public static string SourceWorking => Get();

    public static string StatusDescription => Get();

    public static string Unknown => Get();

    public static string UsageHint => Get();

    internal static ResourceManager Resources { get; } = new(typeof(Text));

    public static string Since(string time) => string.Format(CultureInfo.CurrentCulture, SinceFormat, time);

    public static string LastSeen(string time) => string.Format(CultureInfo.CurrentCulture, LastSeenFormat, time);

    public static string Evidence(int shown, int total) =>
        string.Format(CultureInfo.CurrentCulture, EvidenceFormat, shown, total);

    public static string IncidentNotFound(long id) =>
        string.Format(CultureInfo.CurrentCulture, IncidentNotFoundFormat, id);

    public static string InvalidLimit(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, InvalidLimitFormat, maximum);

    private static string Get([CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new MissingManifestResourceException($"There is no text named '{name}'.");
}
