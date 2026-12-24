using System.Globalization;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Application.Documents;
using Secuvara.Application.Incidents;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Reports;

/// <summary>Sums up what happened in a period. Contains no log excerpts, requests or account names.</summary>
public sealed class SecurityReports(
    IIncidentReader incidents,
    RuleCatalog rules,
    SensorDirectory sensors,
    IAuditLog audit,
    Edition edition,
    TimeProvider timeProvider)
{
    public const int MaxDays = 365;

    private const int MaxHighlights = 10;
    private const int MaxTargets = 5;
    private const int MaxRulesWithAdvice = 3;
    private const string VisibilityRule = "SELF-001";

    /// <summary>Returns the period that ends now, or null when the number of days is not allowed.</summary>
    public ReportPeriod? LastDays(int days)
    {
        var now = timeProvider.GetUtcNow();
        return days is >= 1 and <= MaxDays ? new ReportPeriod(now.AddDays(-days), now) : null;
    }

    public async Task<Document> CreateAsync(
        ReportPeriod period, string language, DetailLevel detail, CancellationToken cancellationToken, bool isDigest = false)
    {
        var texts = ReportTexts.In(language);
        var zone = timeProvider.LocalTimeZone;
        var found = await incidents.ListActiveAsync(period, cancellationToken);
        var open = await incidents.CountOpenAsync(cancellationToken);
        var targets = await incidents.CountByTargetAsync(period, cancellationToken);

        return new Document(
            edition.Label(texts.ReportTitle),
            language,
            [
                new Paragraph(texts.Format(
                    texts.ReportPeriod, texts.FormatTime(period.From, zone), texts.FormatTime(period.To, zone))),
                Summarize(texts, found),
                CountBySeverity(texts, found, open),
                .. Highlights(texts, found, language, detail, zone),
                .. AttackTypes(texts, found, language, detail),
                .. Targets(texts, targets, detail),
                .. OpenWork(texts, open),
                .. BlindSpots(texts, found),
                .. Advice(texts, found, language),
                new Paragraph(texts.DescribeZone(period.To, zone)),
                .. isDigest ? [new Paragraph(texts.DigestHint)] : Array.Empty<Block>(),
            ]);
    }

    /// <summary>Creates a file for somebody and records that they have it.</summary>
    public async Task<string> ExportAsync(
        Actor actor,
        ReportPeriod period,
        ReportFormat format,
        string language,
        DetailLevel detail,
        CancellationToken cancellationToken)
    {
        var content = format == ReportFormat.Csv
            ? await ListAsync(period, language, cancellationToken)
            : HtmlFormat.Write(await CreateAsync(period, language, detail, cancellationToken));
        var days = (period.To - period.From).TotalDays.ToString("0", CultureInfo.InvariantCulture);

        await audit.WriteAsync(
            AuditEntry.Create(
                timeProvider.GetUtcNow(), actor, AuditActions.ReportExported, after: $"{format}, {days}d".ToLowerInvariant()),
            cancellationToken);

        return content;
    }

    private async Task<string> ListAsync(ReportPeriod period, string language, CancellationToken cancellationToken)
    {
        var texts = ReportTexts.In(language);

        return Csv.Write(texts.CsvSeparator, [
            [
                "ID", texts.Incident, texts.Severity, texts.Status, texts.Outcome, texts.Source, texts.Host,
                $"{texts.FirstSeen} (UTC)", $"{texts.LastSeen} (UTC)", texts.Rules, texts.AuthorizedTest,
            ],
            .. (await incidents.ListActiveAsync(period, cancellationToken)).Select(IReadOnlyList<string> (summary) =>
            [
                summary.Incident.Id.ToString(CultureInfo.InvariantCulture),
                rules.Describe(summary.RuleIds[0], language).Title,
                texts.Severities[summary.Incident.Severity],
                texts.Statuses[summary.Incident.Status],
                texts.Outcomes[summary.Incident.Outcome],
                summary.Incident.SourceIp ?? string.Empty,
                string.Join(", ", summary.Incident.Hosts),
                FormatForSpreadsheet(summary.Incident.FirstSeenAtUtc),
                FormatForSpreadsheet(summary.Incident.LastSeenAtUtc),
                string.Join(' ', summary.RuleIds),
                summary.Pentest?.Name ?? string.Empty,
            ]),
        ]);
    }

    private static string FormatForSpreadsheet(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static Paragraph Summarize(ReportTexts texts, IReadOnlyList<IncidentSummary> found)
    {
        var critical = found.Count(summary => summary.Incident.Severity == Severity.Critical);

        return critical > 0
            ? new Paragraph(texts.Format(texts.CriticalIncidents, critical), IsWarning: true)
            : new Paragraph(found.Count == 0 ? texts.NoIncidents : texts.NoCriticalIncidents);
    }

    private static Table CountBySeverity(
        ReportTexts texts, IReadOnlyList<IncidentSummary> found, IReadOnlyDictionary<Severity, int> open) => new(
            [texts.Severity, texts.InPeriod, texts.OpenNow],
            [
                .. Enum.GetValues<Severity>().OrderDescending().Select(IReadOnlyList<string> (severity) =>
                [
                    texts.Severities[severity],
                    Number(texts, found.Count(summary => summary.Incident.Severity == severity)),
                    Number(texts, open.GetValueOrDefault(severity)),
                ]),
            ]);

    private IEnumerable<Block> Highlights(
        ReportTexts texts, IReadOnlyList<IncidentSummary> found, string language, DetailLevel detail, TimeZoneInfo zone)
    {
        // A false alarm is not worth the attention of the reader.
        var serious = found.Where(summary => summary.Incident.Status != IncidentStatus.FalsePositive)
            .OrderByDescending(summary => summary.Incident.Severity)
            .ThenByDescending(summary => summary.Incident.LastSeenAtUtc)
            .ToList();

        if (serious.Count == 0)
        {
            yield break;
        }

        yield return new Heading(texts.Highlights);
        yield return IncidentTable.Create(texts, rules, serious.Take(MaxHighlights), language, detail, zone);

        if (serious.Count > MaxHighlights)
        {
            yield return new Paragraph(texts.Format(texts.HighlightsShortened, MaxHighlights, serious.Count));
        }
    }

    private IEnumerable<Block> AttackTypes(
        ReportTexts texts, IReadOnlyList<IncidentSummary> found, string language, DetailLevel detail)
    {
        var counts = found.SelectMany(summary => summary.RuleIds)
            .CountBy(rule => rule)
            .OrderByDescending(count => count.Value)
            .ThenBy(count => count.Key, StringComparer.Ordinal)
            .ToList();

        if (counts.Count == 0)
        {
            yield break;
        }

        var isTechnical = detail == DetailLevel.Technical;

        yield return new Heading(texts.AttackTypes);
        yield return new Table(
            [texts.AttackType, texts.Incidents, .. isTechnical ? [texts.Rules, "MITRE ATT&CK"] : Array.Empty<string>()],
            [
                .. counts.Select(IReadOnlyList<string> (count) =>
                [
                    rules.Describe(count.Key, language).Title,
                    Number(texts, count.Value),
                    .. isTechnical
                        ? [count.Key, string.Join(", ", rules.MitreTechniques(count.Key))]
                        : Array.Empty<string>(),
                ]),
            ]);
    }

    private static IEnumerable<Block> Targets(ReportTexts texts, IReadOnlyList<TargetCount> targets, DetailLevel detail)
    {
        if (targets.Count == 0)
        {
            yield break;
        }

        var isTechnical = detail == DetailLevel.Technical;

        yield return new Heading(texts.Targets);
        yield return new Table(
            [texts.Target, .. isTechnical ? [texts.Host] : Array.Empty<string>(), texts.Incidents],
            [
                .. targets.Take(MaxTargets).Select(IReadOnlyList<string> (target) =>
                [
                    texts.DescribeTarget(target.Source),
                    .. isTechnical ? [target.Host] : Array.Empty<string>(),
                    Number(texts, target.Incidents),
                ]),
            ]);
    }

    private static IEnumerable<Block> OpenWork(ReportTexts texts, IReadOnlyDictionary<Severity, int> open)
    {
        var count = open.Values.Sum();

        yield return new Heading(texts.OpenWork);
        yield return new Paragraph(count == 0 ? texts.NoOpenWork : texts.Format(texts.OpenWorkCount, count));
    }

    private IEnumerable<Block> BlindSpots(ReportTexts texts, IReadOnlyList<IncidentSummary> found)
    {
        var machines = sensors.GetMachines();
        var blind = machines.SelectMany(machine => BlindSpots(texts, machine.Status)
            .Select(problem => machines.Count == 1 ? problem : $"{machine.Name}: {problem}")).ToList();
        var losses = found.Count(summary => summary.RuleIds.Contains(VisibilityRule));

        yield return new Heading(texts.BlindSpots);

        if (blind.Count == 0)
        {
            yield return new Paragraph(texts.NoBlindSpots);
        }

        foreach (var problem in blind)
        {
            yield return new Paragraph(problem, IsWarning: true);
        }

        if (losses > 0)
        {
            yield return new Paragraph(texts.Format(texts.VisibilityLost, losses));
        }

        yield return new Paragraph(texts.OnlyWatchedSources);
    }

    private static IEnumerable<string> BlindSpots(ReportTexts texts, SensorStatus status) => status.State switch
    {
        SensorState.NeverConnected => [texts.SensorNeverConnected],
        SensorState.Lost => [texts.SensorLost],
        _ => status.Sources.Where(source => source.IsBlind)
            .Select(source => texts.Format(texts.BlindSources[source.State], texts.DescribeTarget(source.Name))),
    };

    private IEnumerable<Block> Advice(ReportTexts texts, IReadOnlyList<IncidentSummary> found, string language)
    {
        var important = found.Where(summary => summary.Incident.Status is IncidentStatus.New or IncidentStatus.Investigating)
            .OrderByDescending(summary => summary.Incident.Severity)
            .Select(summary => summary.RuleIds[0])
            .Distinct()
            .Take(MaxRulesWithAdvice)
            .Select(rule => rules.Describe(rule, language))
            .ToList();

        if (important.Count > 0)
        {
            yield return new Heading(texts.WhatToDo);
        }

        foreach (var rule in important)
        {
            yield return new Paragraph(rule.Title);
            yield return new Bullets(rule.Advice);
        }
    }

    private static string Number(ReportTexts texts, int number) => number.ToString("N0", texts.Culture);
}

public enum ReportFormat
{
    Html,
    Csv,
}
