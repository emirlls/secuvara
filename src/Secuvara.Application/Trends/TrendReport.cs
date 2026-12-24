using Secuvara.Application.Incidents;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;

namespace Secuvara.Application.Trends;

/// <summary>
/// What started in the last days, in numbers. False alarms and authorized tests are not attacks, so
/// they are only counted on their own.
/// </summary>
public sealed record TrendReport
{
    private const int MaxListed = 5;

    /// <summary>Every day of the period, oldest first.</summary>
    public required IReadOnlyList<DayCount> Days { get; init; }

    public required int Incidents { get; init; }

    /// <summary>The incidents of as many days before.</summary>
    public required int PreviousIncidents { get; init; }

    /// <summary>The incidents that left traces inside, instead of only attempts.</summary>
    public required int Inside { get; init; }

    public required int FalseAlarms { get; init; }

    public required int AuthorizedTests { get; init; }

    /// <summary>How many different addresses the incidents came from.</summary>
    public required int SourceCount { get; init; }

    /// <summary>How many incidents got as far as each stage, and no further.</summary>
    public required IReadOnlyDictionary<AttackStage, int> Stages { get; init; }

    /// <summary>The rules that were satisfied in most incidents.</summary>
    public required IReadOnlyList<NamedCount> Rules { get; init; }

    public required IReadOnlyList<NamedCount> Sources { get; init; }

    public required IReadOnlyList<NamedCount> Hosts { get; init; }

    /// <param name="found">At least the incidents of the period and of the one before.</param>
    /// <param name="days">The length of the period.</param>
    /// <param name="today">The last day of the period.</param>
    /// <param name="zone">Decides when a day begins.</param>
    public static TrendReport Create(
        IReadOnlyCollection<IncidentSummary> found, int days, DateOnly today, TimeZoneInfo zone)
    {
        var byDay = found.ToLookup(summary => DayOf(summary.Incident.FirstSeenAtUtc, zone));
        var period = DaysUntil(today, days);
        var all = period.SelectMany(day => byDay[day]).ToList();
        var attacks = all.Where(IsReal).Select(summary => summary.Incident).ToList();
        var sources = Count(attacks.Select(incident => incident.SourceIp).OfType<string>());

        return new TrendReport
        {
            Days = [.. period.Select(day => CountDay(day, byDay[day]))],
            Incidents = attacks.Count,
            PreviousIncidents = DaysUntil(today.AddDays(-days), days).Sum(day => byDay[day].Count(IsReal)),
            Inside = attacks.Count(IsInside),
            FalseAlarms = all.Count(IsFalseAlarm),
            AuthorizedTests = all.Count(summary => !IsFalseAlarm(summary) && summary.Pentest is not null),
            SourceCount = sources.Count,
            Stages = CountStages(attacks.CountBy(incident => incident.Stage)),
            Rules = [.. Count(all.Where(IsReal).SelectMany(summary => summary.RuleIds)).Take(MaxListed)],
            Sources = [.. sources.Take(MaxListed)],
            Hosts = [.. Count(attacks.SelectMany(incident => incident.Hosts)).Take(MaxListed)],
        };
    }

    /// <summary>Adds the stages that nobody reached.</summary>
    public static IReadOnlyDictionary<AttackStage, int> CountStages(IEnumerable<KeyValuePair<AttackStage, int>> counts)
    {
        var known = counts.ToDictionary();
        return Enum.GetValues<AttackStage>().ToDictionary(stage => stage, stage => known.GetValueOrDefault(stage));
    }

    private static DayCount CountDay(DateOnly day, IEnumerable<IncidentSummary> found)
    {
        var attacks = found.Where(IsReal).ToList();
        var inside = attacks.Count(summary => IsInside(summary.Incident));
        return new DayCount(day, attacks.Count - inside, inside);
    }

    private static List<DateOnly> DaysUntil(DateOnly last, int count) =>
        [.. Enumerable.Range(1 - count, count).Select(last.AddDays)];

    private static DateOnly DayOf(DateTimeOffset time, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);

    private static bool IsReal(IncidentSummary summary) => !IsFalseAlarm(summary) && summary.Pentest is null;

    private static bool IsFalseAlarm(IncidentSummary summary) => summary.Incident.Status == IncidentStatus.FalsePositive;

    private static bool IsInside(Incident incident) => incident.Stage >= AttackStage.Access;

    private static List<NamedCount> Count(IEnumerable<string> names) =>
    [
        .. names.CountBy(name => name)
            .OrderByDescending(count => count.Value)
            .ThenBy(count => count.Key, StringComparer.Ordinal)
            .Select(count => new NamedCount(count.Key, count.Value)),
    ];
}

/// <param name="Date">The day on which the incidents started.</param>
/// <param name="Outside">Those without a trace inside.</param>
/// <param name="Inside">Those that left traces inside.</param>
public sealed record DayCount(DateOnly Date, int Outside, int Inside);

public sealed record NamedCount(string Name, int Count);
