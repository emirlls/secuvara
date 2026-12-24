using Secuvara.Application.Detection;
using Secuvara.Application.Documents;
using Secuvara.Application.Incidents;
using Secuvara.Application.Reports;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Mail;

/// <summary>Writes mails in the language and the detail that a recipient wants.</summary>
public sealed class MailWriter(RuleCatalog rules, PanelLink panel, SecurityReports reports, TimeProvider timeProvider)
{
    private const string SubjectPrefix = "[Secuvara]";
    private const int MaxListed = 50;

    /// <summary>Tells about one incident.</summary>
    public MailContent WriteNotice(Recipient recipient, IncidentSummary summary)
    {
        var texts = ReportTexts.In(recipient.Language);
        var incident = summary.Incident;
        var found = summary.RuleIds.Select(rule => rules.Describe(rule, recipient.Language)).ToList();
        var subject = $"{texts.Severities[incident.Severity]}: {found[0].Title}";

        if (summary.Pentest is not null)
        {
            subject = $"{texts.AuthorizedTest}, {subject}";
        }

        return ToContent($"{subject} ({incident.HostText})", new Document(subject, recipient.Language, [
            CreateFacts(texts, recipient.Detail, summary),
            new Heading(texts.WhatHappened),
            .. found.Select(rule => new Paragraph(
                found.Count == 1 || rule.Description.Length == 0 ? rule.Description : $"{rule.Title}. {rule.Description}")),
            new Heading(texts.WhatToDo),
            new Bullets([.. found.SelectMany(rule => rule.Advice).Distinct()]),
            panel.ToIncident(incident.Id) is { } address
                ? new Link(texts.Format(texts.OpenIncident, incident.Id), address)
                : new Paragraph(texts.Format(texts.FindIncident, incident.Id)),
            CreateFooter(texts),
        ]));
    }

    /// <summary>Tells about many incidents at once.</summary>
    public MailContent WriteCombined(Recipient recipient, IReadOnlyList<IncidentSummary> incidents)
    {
        var texts = ReportTexts.In(recipient.Language);
        var subject = texts.Format(texts.CombinedSubject, incidents.Count);
        var listed = incidents.OrderByDescending(summary => summary.Incident.Severity).Take(MaxListed);

        return ToContent(subject, new Document(subject, recipient.Language, [
            new Paragraph(texts.CombinedIntro),
            IncidentTable.Create(
                texts, rules, listed, recipient.Language, recipient.Detail, timeProvider.LocalTimeZone),
            .. incidents.Count > MaxListed
                ? [new Paragraph(texts.Format(texts.HighlightsShortened, MaxListed, incidents.Count))]
                : Array.Empty<Block>(),
            .. panel.Address is { } address ? [new Link("Secuvara", address)] : Array.Empty<Block>(),
            CreateFooter(texts),
        ]));
    }

    public async Task<MailContent> WriteDigestAsync(
        Recipient recipient, ReportPeriod period, CancellationToken cancellationToken)
    {
        var report = await reports.CreateAsync(
            period, recipient.Language, recipient.Detail, cancellationToken, isDigest: true);
        return ToContent(report.Title, report);
    }

    public static MailContent WriteTest(string language)
    {
        var texts = ReportTexts.In(language);
        return ToContent(texts.TestSubject, new Document(texts.TestSubject, language, [new Paragraph(texts.TestBody)]));
    }

    private Table CreateFacts(ReportTexts texts, DetailLevel detail, IncidentSummary summary)
    {
        var incident = summary.Incident;
        var zone = timeProvider.LocalTimeZone;
        List<IReadOnlyList<string>> facts =
        [
            [texts.Severity, texts.Severities[incident.Severity]],
            [texts.Outcome, texts.Outcomes[incident.Outcome]],
            [texts.Host, string.Join(", ", incident.Hosts)],
            [texts.FirstSeen, texts.FormatTime(incident.FirstSeenAtUtc, zone)],
            [texts.LastSeen, texts.FormatTime(incident.LastSeenAtUtc, zone)],
        ];

        if (summary.Pentest is { } pentest)
        {
            facts.Insert(0, [texts.AuthorizedTest, pentest.Name]);
        }

        if (detail == DetailLevel.Technical)
        {
            facts.Add([texts.Source, incident.SourceIp ?? texts.UnknownSource]);
            facts.Add([texts.Rules, string.Join(", ", summary.RuleIds)]);
            facts.Add(["MITRE ATT&CK", string.Join(", ", summary.RuleIds.SelectMany(rules.MitreTechniques).Distinct())]);
        }

        return new Table([], [.. facts.Where(fact => fact[1].Length > 0)]);
    }

    private Paragraph CreateFooter(ReportTexts texts) =>
        new(texts.DescribeZone(timeProvider.GetUtcNow(), timeProvider.LocalTimeZone));

    private static MailContent ToContent(string subject, Document document) =>
        new($"{SubjectPrefix} {subject}", HtmlFormat.Write(document), TextFormat.Write(document));
}
