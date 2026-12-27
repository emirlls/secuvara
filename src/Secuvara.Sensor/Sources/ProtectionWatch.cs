using System.Globalization;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>Decides when a protection that is off is worth a report: after a while, and then twice a day.</summary>
/// <param name="position">The position from before a restart, or null.</param>
internal sealed class ProtectionWatch(string? position)
{
    private const string NotReported = "on";

    /// <summary>Updates and installers turn the protection off for a moment.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromMinutes(15);

    // Reports of one machine only belong to the same incident when they are less than a day apart.
    private static readonly TimeSpan s_reminder = TimeSpan.FromHours(12);

    private DateTimeOffset? _offSince;
    private DateTimeOffset? _reported = Parse(position);

    /// <summary>When it was last reported, so that a restart does not repeat it.</summary>
    public string Position => _reported?.ToString("O", CultureInfo.InvariantCulture) ?? NotReported;

    /// <summary>Returns the report, or null when there is nothing to say.</summary>
    public CollectedEvent? Check(bool isOn, DateTimeOffset now)
    {
        if (isOn)
        {
            _offSince = _reported = null;
            return null;
        }

        _offSince ??= now;

        // The clock may have been wrong at the last report.
        var isDue = _reported is { } reported
            ? (now - reported).Duration() >= s_reminder
            : now - _offSince >= Patience;

        if (!isDue)
        {
            return null;
        }

        _reported = now;

        return new CollectedEvent(
            CollectedEventTypes.ProtectionDisabled,
            now,
            $"Defender/state/{Position}",
            SourceIp: null,
            User: null,
            "The real-time protection of Microsoft Defender is still off.")
        {
            Target = WindowsDefenderEventParser.RealtimeProtection,
        };
    }

    private static DateTimeOffset? Parse(string? position) =>
        DateTimeOffset.TryParseExact(
            position, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var reported) ? reported : null;
}
