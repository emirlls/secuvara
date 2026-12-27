using Secuvara.Domain.Detection;

namespace Secuvara.Application.Settings;

/// <summary>Settings that take effect while the server is running.</summary>
public sealed record PanelSettings
{
    public string Language { get; init; } = "en";

    public string Theme { get; init; } = "system";

    public int EventRetentionDays { get; init; } = 3;

    public int IncidentRetentionDays { get; init; } = 180;

    public int AuditRetentionDays { get; init; } = 365;

    /// <summary>How large the database may become before events without an alert are deleted early.</summary>
    public int StorageLimitGigabytes { get; init; } = 5;

    /// <summary>Addresses and networks whose X-Forwarded-For header is believed.</summary>
    public IReadOnlyList<string> TrustedProxies { get; init; } = [];

    /// <summary>Whether the source of an attack on logins is blocked without waiting for a person.</summary>
    public bool BlocksAutomatically { get; init; }

    public int AutomaticBlockHours { get; init; } = 24;

    /// <summary>Whether to ask GitHub once a day for a newer version.</summary>
    public bool ChecksForUpdates { get; init; }

    public int MailRetentionDays { get; init; } = 90;

    /// <summary>The mail server, or empty when no mail is sent.</summary>
    public string SmtpHost { get; init; } = string.Empty;

    public int SmtpPort { get; init; } = 587;

    public string SmtpSecurity { get; init; } = "starttls";

    /// <summary>Empty when the mail server does not ask for a user.</summary>
    public string SmtpUser { get; init; } = string.Empty;

    public string SmtpSenderName { get; init; } = "Secuvara";

    public string SmtpSenderAddress { get; init; } = string.Empty;

    /// <summary>A certificate to trust in addition to those of the system, in Base64, or empty.</summary>
    public string SmtpCertificateAuthority { get; init; } = string.Empty;

    /// <summary>The most mails about incidents that one recipient gets in an hour.</summary>
    public int MailHourlyLimit { get; init; } = 10;

    /// <summary>The hour of the day for digests, in the time zone of the server.</summary>
    public int MailDigestHour { get; init; } = 8;

    public IReadOnlyList<string> DisabledRules { get; init; } = [];

    /// <summary>The thresholds that differ from those of the rules, by rule ID.</summary>
    public IReadOnlyDictionary<string, RuleThreshold> RuleThresholds { get; init; } =
        new Dictionary<string, RuleThreshold>();

    public IReadOnlyList<RuleException> RuleExceptions { get; init; } = [];

    /// <summary>Keeps the number of a removed exception from being used again.</summary>
    public int LastExceptionId { get; init; }
}

/// <param name="Version">Grows with every change, so that nobody overwrites a change they did not see.</param>
public sealed record VersionedSettings(PanelSettings Values, int Version);
