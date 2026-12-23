namespace Secuvara.Application.Settings;

/// <summary>Settings that take effect while the server is running.</summary>
public sealed record PanelSettings
{
    public string Language { get; init; } = "en";

    public string Theme { get; init; } = "system";

    public int EventRetentionDays { get; init; } = 3;

    public int IncidentRetentionDays { get; init; } = 180;

    public int AuditRetentionDays { get; init; } = 365;

    /// <summary>Addresses and networks whose X-Forwarded-For header is believed.</summary>
    public IReadOnlyList<string> TrustedProxies { get; init; } = [];

    public IReadOnlyList<string> DisabledRules { get; init; } = [];
}

/// <param name="Version">Grows with every change, so that nobody overwrites a change they did not see.</param>
public sealed record VersionedSettings(PanelSettings Values, int Version);
