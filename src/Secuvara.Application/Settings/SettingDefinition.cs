using System.Globalization;

namespace Secuvara.Application.Settings;

/// <summary>Describes a setting once, for the command line and the web panel.</summary>
public sealed class SettingDefinition
{
    private readonly Func<PanelSettings, string> _get;
    private readonly Func<PanelSettings, string, PanelSettings?> _change;

    private SettingDefinition(
        string key, string allowed, Func<PanelSettings, string> get, Func<PanelSettings, string, PanelSettings?> change)
    {
        Key = key;
        Allowed = allowed;
        _get = get;
        _change = change;
    }

    public static IReadOnlyList<string> Languages { get; } = ["en", "tr"];

    public static IReadOnlyList<string> Themes { get; } = ["system", "light", "dark"];

    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        Choice("language", Languages, s => s.Language, (s, value) => s with { Language = value }),
        Choice("theme", Themes, s => s.Theme, (s, value) => s with { Theme = value }),
        Number("retention.events", 1, 30, s => s.EventRetentionDays, (s, value) => s with { EventRetentionDays = value }),
        Number("retention.incidents", 30, 3650, s => s.IncidentRetentionDays, (s, value) => s with { IncidentRetentionDays = value }),
        Number("retention.audit", 90, 3650, s => s.AuditRetentionDays, (s, value) => s with { AuditRetentionDays = value }),
        new(
            "web.trustedProxies",
            "10.0.0.1, 10.0.0.0/24",
            s => string.Join(", ", s.TrustedProxies),
            (s, value) => TrustedNetwork.ParseList(value) is { } networks ? s with { TrustedProxies = networks } : null),
    ];

    public string Key { get; }

    /// <summary>The values that are accepted, such as "en, tr" or "1-30", or an example.</summary>
    public string Allowed { get; }

    public static SettingDefinition? Find(string key) => All.FirstOrDefault(definition => definition.Key == key);

    public string Get(PanelSettings settings) => _get(settings);

    /// <summary>Returns the changed settings, or null when the value is not allowed.</summary>
    public PanelSettings? Change(PanelSettings settings, string value) => _change(settings, value);

    private static SettingDefinition Choice(
        string key,
        IReadOnlyList<string> allowed,
        Func<PanelSettings, string> get,
        Func<PanelSettings, string, PanelSettings> change) =>
        new(key, string.Join(", ", allowed), get, (s, value) => allowed.Contains(value) ? change(s, value) : null);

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
