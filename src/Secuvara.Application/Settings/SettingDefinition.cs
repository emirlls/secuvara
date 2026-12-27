using System.Globalization;
using Secuvara.Application.Mail;

namespace Secuvara.Application.Settings;

/// <summary>Describes a setting once, for the command line and the web panel.</summary>
public sealed class SettingDefinition
{
    /// <summary>The value of smtp.security that lets others on the network read the mails.</summary>
    internal const string Unencrypted = "none";

    private const int MaxLineLength = 256;

    private readonly Func<PanelSettings, string> _get;
    private readonly Func<PanelSettings, string, PanelSettings?> _change;

    private readonly Func<PanelSettings, string> _describe;

    private SettingDefinition(
        string key,
        string allowed,
        Func<PanelSettings, string> get,
        Func<PanelSettings, string, PanelSettings?> change,
        Func<PanelSettings, string>? describe = null)
    {
        Key = key;
        Allowed = allowed;
        _get = get;
        _change = change;
        _describe = describe ?? get;
    }

    public static IReadOnlyList<string> Languages { get; } = ["en", "tr"];

    public static IReadOnlyList<string> Themes { get; } = ["system", "light", "dark"];

    public static IReadOnlyList<string> SmtpSecurities { get; } = ["starttls", "tls", Unencrypted];

    private static IReadOnlyList<string> Switch { get; } = ["off", "on"];

    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        Choice("language", Languages, s => s.Language, (s, value) => s with { Language = value }),
        Choice("theme", Themes, s => s.Theme, (s, value) => s with { Theme = value }),
        Choice("updates.check", Switch, s => Switch[s.ChecksForUpdates ? 1 : 0], (s, value) => s with { ChecksForUpdates = value == Switch[1] }),
        Number("retention.events", 1, 30, s => s.EventRetentionDays, (s, value) => s with { EventRetentionDays = value }),
        Number("retention.incidents", 30, 3650, s => s.IncidentRetentionDays, (s, value) => s with { IncidentRetentionDays = value }),
        Number("retention.audit", 90, 3650, s => s.AuditRetentionDays, (s, value) => s with { AuditRetentionDays = value }),
        Number("retention.mail", 30, 3650, s => s.MailRetentionDays, (s, value) => s with { MailRetentionDays = value }),
        Number("storage.limit", 1, 1000, s => s.StorageLimitGigabytes, (s, value) => s with { StorageLimitGigabytes = value }),
        new(
            "smtp.host",
            "mail.example.com",
            s => s.SmtpHost,
            (s, value) => value.Length == 0 || Uri.CheckHostName(value) != UriHostNameType.Unknown
                ? s with { SmtpHost = value }
                : null),
        Number("smtp.port", 1, 65535, s => s.SmtpPort, (s, value) => s with { SmtpPort = value }),
        Choice("smtp.security", SmtpSecurities, s => s.SmtpSecurity, (s, value) => s with { SmtpSecurity = value }),
        Line("smtp.user", "alerts@example.com", s => s.SmtpUser, (s, value) => s with { SmtpUser = value }),
        new(
            "smtp.senderAddress",
            "alerts@example.com",
            s => s.SmtpSenderAddress,
            (s, value) => value.Length == 0 ? s with { SmtpSenderAddress = value }
                : MailAddresses.Parse(value) is { } address ? s with { SmtpSenderAddress = address }
                : null),
        Line("smtp.senderName", "Secuvara", s => s.SmtpSenderName, (s, value) => s with { SmtpSenderName = value }),
        new(
            "smtp.certificateAuthority",
            "-----BEGIN CERTIFICATE-----",
            s => s.SmtpCertificateAuthority,
            (s, value) => TrustedCertificate.Normalize(value) is { } certificate
                ? s with { SmtpCertificateAuthority = certificate }
                : null,
            s => TrustedCertificate.Describe(s.SmtpCertificateAuthority)),
        Number("mail.hourlyLimit", 1, 100, s => s.MailHourlyLimit, (s, value) => s with { MailHourlyLimit = value }),
        Number("mail.digestHour", 0, 23, s => s.MailDigestHour, (s, value) => s with { MailDigestHour = value }),
        new(
            "web.trustedProxies",
            "10.0.0.1, 10.0.0.0/24",
            s => string.Join(", ", s.TrustedProxies),
            (s, value) => TrustedNetwork.ParseList(value) is { } networks ? s with { TrustedProxies = networks } : null),
        Choice("blocking.automatic", Switch, s => Switch[s.BlocksAutomatically ? 1 : 0], (s, value) => s with { BlocksAutomatically = value == Switch[1] }),
        Number("blocking.hours", 1, 720, s => s.AutomaticBlockHours, (s, value) => s with { AutomaticBlockHours = value }),
    ];

    public string Key { get; }

    /// <summary>The values that are accepted, such as "en, tr" or "1-30", or an example.</summary>
    public string Allowed { get; }

    public static SettingDefinition? Find(string key) => All.FirstOrDefault(definition => definition.Key == key);

    public string Get(PanelSettings settings) => _get(settings);

    /// <summary>Returns the value in a form that fits on a line.</summary>
    public string Describe(PanelSettings settings) => _describe(settings);

    /// <summary>Returns the changed settings, or null when the value is not allowed.</summary>
    public PanelSettings? Change(PanelSettings settings, string value) => _change(settings, value);

    private static SettingDefinition Choice(
        string key,
        IReadOnlyList<string> allowed,
        Func<PanelSettings, string> get,
        Func<PanelSettings, string, PanelSettings> change) =>
        new(key, string.Join(", ", allowed), get, (s, value) => allowed.Contains(value) ? change(s, value) : null);

    private static SettingDefinition Line(
        string key, string example, Func<PanelSettings, string> get, Func<PanelSettings, string, PanelSettings> change) =>
        new(key, example, get, (s, value) => value.Length <= MaxLineLength && !value.Any(char.IsControl) ? change(s, value) : null);

    private static SettingDefinition Number(
        string key,
        int minimum,
        int maximum,
        Func<PanelSettings, int> get,
        Func<PanelSettings, int, PanelSettings> change) =>
        new(
            key,
            $"{minimum}-{maximum}",
            s => get(s).ToString(CultureInfo.InvariantCulture),
            (s, value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number >= minimum && number <= maximum
                    ? change(s, number)
                    : null);
}
