using System.Globalization;
using Secuvara.Application.Testing;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Sensors;
using Secuvara.Domain.Testing;

namespace Secuvara.Application.Reports;

/// <summary>
/// The words of mails and reports in one language. A text that a language lacks fails the build.
/// </summary>
internal sealed partial record ReportTexts
{
    private static readonly Dictionary<string, ReportTexts> s_languages = new() { ["en"] = English, ["tr"] = Turkish };

    public required CultureInfo Culture { get; init; }

    /// <summary>Separates the columns of tables where spreadsheets expect it in this language.</summary>
    public required char CsvSeparator { get; init; }

    public required IReadOnlyDictionary<Severity, string> Severities { get; init; }

    public required IReadOnlyDictionary<IncidentStatus, string> Statuses { get; init; }

    public required IReadOnlyDictionary<AttackOutcome, string> Outcomes { get; init; }

    public required IReadOnlyDictionary<SourceState, string> BlindSources { get; init; }

    public required IReadOnlyDictionary<AttackKind, string> AttackKinds { get; init; }

    public required IReadOnlyDictionary<ActionOutcome, string> ActionOutcomes { get; init; }

    public required IReadOnlyDictionary<MissReason, string> MissReasons { get; init; }

    public required string Severity { get; init; }

    public required string Incident { get; init; }

    public required string Status { get; init; }

    public required string Outcome { get; init; }

    public required string Source { get; init; }

    public required string UnknownSource { get; init; }

    public required string Host { get; init; }

    public required string FirstSeen { get; init; }

    public required string LastSeen { get; init; }

    public required string Rules { get; init; }

    public required string WhatHappened { get; init; }

    public required string WhatToDo { get; init; }

    public required string OpenIncident { get; init; }

    public required string FindIncident { get; init; }

    public required string TimeZone { get; init; }

    public required string CombinedSubject { get; init; }

    public required string CombinedIntro { get; init; }

    public required string ReportTitle { get; init; }

    public required string ReportPeriod { get; init; }

    public required string NoIncidents { get; init; }

    public required string NoCriticalIncidents { get; init; }

    public required string CriticalIncidents { get; init; }

    public required string InPeriod { get; init; }

    public required string OpenNow { get; init; }

    public required string Highlights { get; init; }

    public required string HighlightsShortened { get; init; }

    public required string AttackTypes { get; init; }

    public required string AttackType { get; init; }

    public required string Incidents { get; init; }

    public required string Targets { get; init; }

    public required string Target { get; init; }

    public required string WindowsLogon { get; init; }

    public required string Website { get; init; }

    public required string OpenWork { get; init; }

    public required string NoOpenWork { get; init; }

    public required string OpenWorkCount { get; init; }

    public required string BlindSpots { get; init; }

    public required string NoBlindSpots { get; init; }

    public required string SensorNeverConnected { get; init; }

    public required string SensorLost { get; init; }

    public required string VisibilityLost { get; init; }

    public required string OnlyWatchedSources { get; init; }

    public required string DigestHint { get; init; }

    public required string AuthorizedTest { get; init; }

    public required string PentestTitle { get; init; }

    public required string PentestName { get; init; }

    public required string PentestPeriod { get; init; }

    public required string PentestSources { get; init; }

    public required string PentestAuthorizedBy { get; init; }

    public required string PentestScore { get; init; }

    public required string PentestNothingToJudge { get; init; }

    public required string PentestTime { get; init; }

    public required string PentestAction { get; init; }

    public required string PentestResult { get; init; }

    public required string PentestBasis { get; init; }

    public required string PentestLimits { get; init; }

    public required string TestSubject { get; init; }

    public required string TestBody { get; init; }

    public required string WebhookTestBody { get; init; }

    /// <summary>Falls back to English.</summary>
    public static ReportTexts In(string language) => s_languages.GetValueOrDefault(language) ?? s_languages["en"];

    public string Format(string text, params ReadOnlySpan<object?> values) => string.Format(Culture, text, values);

    public string FormatTime(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(time, zone).ToString("d MMMM yyyy HH:mm", Culture);

    /// <summary>Says which time zone the times are in.</summary>
    public string DescribeZone(DateTimeOffset now, TimeZoneInfo zone)
    {
        var offset = zone.GetUtcOffset(now);
        var sign = offset < TimeSpan.Zero ? '-' : '+';
        return Format(TimeZone, string.Create(CultureInfo.InvariantCulture, $"UTC{sign}{offset:hh\\:mm}"));
    }

    /// <summary>Names a log the way people talk about what it belongs to.</summary>
    public string DescribeTarget(string source) => source switch
    {
        "journal/sshd" or "syslog/auth" => "SSH",
        "eventlog/Security" => WindowsLogon,
        "web/nginx" => Format(Website, "nginx"),
        "web/apache" => Format(Website, "Apache"),
        "web/iis" => Format(Website, "IIS"),
        _ => source,
    };
}
