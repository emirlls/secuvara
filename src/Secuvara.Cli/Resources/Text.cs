using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Secuvara.Cli.Resources;

/// <summary>Texts in the language of the current user.</summary>
internal static class Text
{
    public static string Advice => Get();

    public static string Allowed => Get();

    public static string Confidence => Get();

    public static string ConfidenceHigh => Get();

    public static string ConfidenceLow => Get();

    public static string ConfidenceMedium => Get();

    public static string ConfigDescription => Get();

    public static string ConfigGetDescription => Get();

    public static string ConfigSetDescription => Get();

    public static string ConfigShowDescription => Get();

    public static string Disabled => Get();

    public static string Enabled => Get();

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

    public static string InvalidValueFormat => Get();

    public static string JsonOptionDescription => Get();

    public static string Key => Get();

    public static string LastAdministrator => Get();

    public static string LastSeenFormat => Get();

    public static string LastSeenLabel => Get();

    public static string LimitOptionDescription => Get();

    public static string Mfa => Get();

    public static string MfaResetFormat => Get();

    public static string NoIncidents => Get();

    public static string NoUsers => Get();

    public static string Outcome => Get();

    public static string OutcomeAttempted => Get();

    public static string OutcomeConfirmed => Get();

    public static string OutcomeLikelySucceeded => Get();

    public static string Period => Get();

    public static string PermissionDenied => Get();

    public static string Role => Get();

    public static string RoleAdministrator => Get();

    public static string RoleAnalyst => Get();

    public static string RoleViewer => Get();

    public static string RootDescription => Get();

    public static string Rule => Get();

    public static string RuleDisableDescription => Get();

    public static string RuleEnableDescription => Get();

    public static string RuleIdDescription => Get();

    public static string RuleNotFoundFormat => Get();

    public static string RulesDescription => Get();

    public static string RulesListDescription => Get();

    public static string Saved => Get();

    public static string Sensor => Get();

    public static string SensorConnected => Get();

    public static string SensorLost => Get();

    public static string SensorNeverConnected => Get();

    public static string Server => Get();

    public static string ServerError => Get();

    public static string ServerRunning => Get();

    public static string ServerUnreachable => Get();

    public static string SettingKeyDescription => Get();

    public static string SettingNotFoundFormat => Get();

    public static string SettingValueDescription => Get();

    public static string SetupCodeDescription => Get();

    public static string SetupCodeFormat => Get();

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

    public static string State => Get();

    public static string StatusDescription => Get();

    public static string Unknown => Get();

    public static string UsageHint => Get();

    public static string User => Get();

    public static string UserDescription => Get();

    public static string UserDisableDescription => Get();

    public static string UserEnableDescription => Get();

    public static string UserListDescription => Get();

    public static string UserNameDescription => Get();

    public static string UserNotFoundFormat => Get();

    public static string UserResetMfaDescription => Get();

    public static string Value => Get();

    internal static ResourceManager Resources { get; } = new(typeof(Text));

    public static string Since(string time) => string.Format(CultureInfo.CurrentCulture, SinceFormat, time);

    public static string LastSeen(string time) => string.Format(CultureInfo.CurrentCulture, LastSeenFormat, time);

    public static string Evidence(int shown, int total) =>
        string.Format(CultureInfo.CurrentCulture, EvidenceFormat, shown, total);

    public static string IncidentNotFound(long id) =>
        string.Format(CultureInfo.CurrentCulture, IncidentNotFoundFormat, id);

    public static string InvalidLimit(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, InvalidLimitFormat, maximum);

    public static string InvalidValue(string key, string allowed) =>
        string.Format(CultureInfo.CurrentCulture, InvalidValueFormat, key, allowed);

    public static string MfaReset(string name) =>
        string.Format(CultureInfo.CurrentCulture, MfaResetFormat, name);

    public static string RuleNotFound(string id) =>
        string.Format(CultureInfo.CurrentCulture, RuleNotFoundFormat, id);

    public static string SettingNotFound(string key) =>
        string.Format(CultureInfo.CurrentCulture, SettingNotFoundFormat, key);

    public static string SetupCode(string address, int minutes) =>
        string.Format(CultureInfo.CurrentCulture, SetupCodeFormat, address, minutes);

    public static string UserNotFound(string name) =>
        string.Format(CultureInfo.CurrentCulture, UserNotFoundFormat, name);

    private static string Get([CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new MissingManifestResourceException($"There is no text named '{name}'.");
}
