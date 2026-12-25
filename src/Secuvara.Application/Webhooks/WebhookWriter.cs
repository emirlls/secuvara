using System.Text;
using System.Text.Json;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Reports;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Webhooks;

/// <summary>
/// Writes messages the way each kind of webhook wants them. Names of machines come from outside, so
/// nothing in them may turn into a link, a mention or a format.
/// </summary>
public sealed class WebhookWriter(RuleCatalog rules, PanelLink panel, TimeProvider timeProvider)
{
    private const int SchemaVersion = 1;
    private const int MaxListed = 10;

    // Discord allows 256 and 1024 characters, and escaping may double the length.
    private const int MaxTitleLength = 125;
    private const int MaxValueLength = 300;

    /// <summary>Tells about one incident, or about many at once.</summary>
    public string Write(Webhook webhook, IReadOnlyList<IncidentSummary> incidents)
    {
        var texts = ReportTexts.In(webhook.Language);

        if (webhook.Kind == WebhookKind.Generic)
        {
            return WriteGeneric(incidents.Count == 1 ? "incident" : "incidents", CreateTitle(texts, webhook, incidents), [
                .. incidents.Select(summary => ToValues(webhook, summary)),
            ]);
        }

        var severity = incidents.Max(summary => summary.Incident.Severity);

        if (incidents is [var only])
        {
            return Format(webhook.Kind, new Message(
                CreateTitle(texts, webhook, incidents),
                severity,
                IncidentFacts.Create(texts, rules, only, webhook.Detail, timeProvider.LocalTimeZone),
                Note: null,
                panel.ToIncident(only.Incident.Id),
                texts.Format(texts.OpenIncident, only.Incident.Id)));
        }

        return Format(webhook.Kind, new Message(
            CreateTitle(texts, webhook, incidents),
            severity,
            [
                .. incidents.OrderByDescending(summary => summary.Incident.Severity).Take(MaxListed).Select(summary =>
                    ($"#{summary.Incident.Id}", $"{IncidentFacts.CreateTitle(texts, rules, summary, webhook.Language)} ({summary.Incident.HostText})")),
            ],
            incidents.Count > MaxListed ? texts.Format(texts.HighlightsShortened, MaxListed, incidents.Count) : null,
            panel.Address,
            "Secuvara"));
    }

    public static string WriteTest(Webhook webhook)
    {
        var texts = ReportTexts.In(webhook.Language);

        return webhook.Kind == WebhookKind.Generic
            ? WriteGeneric("test", texts.TestSubject, [])
            : Format(webhook.Kind, new Message(texts.TestSubject, Severity.Low, [], texts.WebhookTestBody, Link: null, string.Empty));
    }

    private string CreateTitle(ReportTexts texts, Webhook webhook, IReadOnlyList<IncidentSummary> incidents) =>
        incidents is [var only]
            ? $"{IncidentFacts.CreateTitle(texts, rules, only, webhook.Language)} ({only.Incident.HostText})"
            : texts.Format(texts.CombinedSubject, incidents.Count);

    private object ToValues(Webhook webhook, IncidentSummary summary)
    {
        var incident = summary.Incident;
        var isTechnical = webhook.Detail == DetailLevel.Technical;

        return new
        {
            incident.Id,
            rules.Describe(summary.RuleIds[0], webhook.Language).Title,
            Severity = ToName(incident.Severity),
            Outcome = ToName(incident.Outcome),
            incident.Hosts,
            FirstSeenAt = incident.FirstSeenAtUtc,
            LastSeenAt = incident.LastSeenAtUtc,
            AuthorizedTest = summary.Pentest?.Name,
            SourceIp = isTechnical ? incident.SourceIp : null,
            Rules = isTechnical ? summary.RuleIds : null,
            Url = panel.ToIncident(incident.Id),
        };
    }

    private static string WriteGeneric(string type, string title, IReadOnlyList<object> incidents) =>
        JsonSerializer.Serialize(new { SchemaVersion, Type = type, Title = title, Incidents = incidents }, JsonSerializerOptions.Web);

    private static string ToName<T>(T value) where T : struct, Enum => JsonNamingPolicy.CamelCase.ConvertName($"{value}");

    private static string Format(WebhookKind kind, Message message)
    {
        message = message with
        {
            Title = Shorten($"[Secuvara] {message.Title}", MaxTitleLength),
            Facts = [.. message.Facts.Select(fact => (fact.Name, Shorten(fact.Value, MaxValueLength)))],
        };

        return JsonSerializer.Serialize(kind switch
        {
            WebhookKind.Slack => FormatSlack(message),
            WebhookKind.Teams => FormatTeams(message),
            _ => FormatDiscord(message),
        });
    }

    private static object FormatSlack(Message message)
    {
        List<string> lines =
        [
            $"*{EscapeSlack(message.Title)}*",
            .. message.Facts.Select(fact => $"{EscapeSlack(fact.Name)}: {EscapeSlack(fact.Value)}"),
        ];

        if (message.Note is not null)
        {
            lines.Add(EscapeSlack(message.Note));
        }

        if (message.Link is not null)
        {
            lines.Add($"<{EscapeSlack(message.Link.AbsoluteUri)}|{EscapeSlack(message.LinkText)}>");
        }

        return new { text = string.Join('\n', lines) };
    }

    // Text runs show everything as it is, unlike text blocks, which understand Markdown.
    private static object FormatTeams(Message message)
    {
        List<object> body =
        [
            Paragraph(new { type = "TextRun", text = message.Title, weight = "Bolder", size = "Medium" }),
            .. message.Facts.Select(fact => Paragraph(
                new { type = "TextRun", text = $"{fact.Name}: ", weight = "Bolder" },
                new { type = "TextRun", text = fact.Value })),
        ];

        if (message.Note is not null)
        {
            body.Add(Paragraph(new { type = "TextRun", text = message.Note }));
        }

        object[] actions = message.Link is null
            ? []
            : [new { type = "Action.OpenUrl", title = message.LinkText, url = message.Link.AbsoluteUri }];

        return new
        {
            type = "message",
            attachments = new[]
            {
                new
                {
                    contentType = "application/vnd.microsoft.card.adaptive",
                    content = new { type = "AdaptiveCard", version = "1.4", body, actions },
                },
            },
        };

        static object Paragraph(params object[] inlines) => new { type = "RichTextBlock", inlines };
    }

    private static object FormatDiscord(Message message) => new
    {
        // Otherwise a name such as @everyone would call the whole server.
        allowed_mentions = new { parse = Array.Empty<string>() },
        embeds = new[]
        {
            new
            {
                title = EscapeMarkdown(message.Title),
                description = message.Note is null ? string.Empty : EscapeMarkdown(message.Note),
                url = message.Link?.AbsoluteUri,
                color = message.Severity switch
                {
                    Severity.Critical => 0xB3261E,
                    Severity.High => 0xD9622B,
                    Severity.Medium => 0xD9A02B,
                    _ => 0x4A7A8C,
                },
                fields = message.Facts.Select(fact => new { name = fact.Name, value = EscapeMarkdown(fact.Value) }),
            },
        },
    };

    private static string EscapeSlack(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);

    private static string EscapeMarkdown(string text)
    {
        var escaped = new StringBuilder(text.Length);

        foreach (var c in text)
        {
            if (c is '\\' or '*' or '_' or '~' or '`' or '|' or '>' or '<' or '[' or ']' or '(' or ')')
            {
                escaped.Append('\\');
            }

            escaped.Append(c);
        }

        return escaped.ToString();
    }

    private static string Shorten(string text, int length) => text.Length <= length ? text : $"{text[..(length - 3)]}...";

    /// <param name="Title">Says what it is about.</param>
    /// <param name="Severity">Decides about the color.</param>
    /// <param name="Facts">Names with their values.</param>
    /// <param name="Note">More to say, or null for nothing.</param>
    /// <param name="Link">Where to read more, or null when only the machine itself can open the panel.</param>
    /// <param name="LinkText">What to call the link.</param>
    private sealed record Message(
        string Title,
        Severity Severity,
        IReadOnlyList<(string Name, string Value)> Facts,
        string? Note,
        Uri? Link,
        string LinkText);
}
