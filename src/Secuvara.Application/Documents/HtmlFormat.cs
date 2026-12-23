using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Secuvara.Application.Documents;

/// <summary>Writes a page that works in mail programs, which ignore style sheets and scripts.</summary>
public static class HtmlFormat
{
    private static readonly HtmlEncoder s_encoder = HtmlEncoder.Create(UnicodeRanges.All);

    private const string Cell = "padding:8px 16px 8px 0;border-bottom:1px solid #cbd7dc;text-align:left;vertical-align:top";

    public static string Write(Document document) =>
        $"""
        <!DOCTYPE html>
        <html lang="{Encode(document.Language)}">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width">
        <title>{Encode(document.Title)}</title>
        </head>
        <body style="margin:0;padding:24px;background:#ffffff;color:#14262e;font-family:system-ui,'Segoe UI',Arial,sans-serif;font-size:16px;line-height:1.5">
        <div style="max-width:760px;margin:0 auto">
        <h1 style="margin:0 0 16px;font-size:26px;line-height:1.2">{Encode(document.Title)}</h1>
        {string.Join('\n', document.Blocks.Select(Write))}
        </div>
        </body>
        </html>

        """.ReplaceLineEndings("\n");

    private static string Write(Block block) => block switch
    {
        Heading heading => $"""<h2 style="margin:28px 0 8px;font-size:19px">{Encode(heading.Text)}</h2>""",
        Paragraph { IsWarning: true } paragraph =>
            $"""<p style="margin:0 0 12px;padding:8px 12px;border-left:4px solid #964400;color:#964400">{Encode(paragraph.Text)}</p>""",
        Paragraph paragraph => $"""<p style="margin:0 0 12px">{Encode(paragraph.Text)}</p>""",
        Bullets bullets =>
            $"""<ul style="margin:0 0 12px;padding-left:22px">{string.Concat(bullets.Items.Select(item => $"<li>{Encode(item)}</li>"))}</ul>""",
        Table table => Write(table),
        Link link =>
            $"""<p style="margin:16px 0"><a style="color:#006a83" href="{Encode(link.Address.AbsoluteUri)}">{Encode(link.Text)}</a></p>""",
        _ => throw new UnreachableException(),
    };

    private static string Write(Table table)
    {
        var hasHeaders = table.Headers.Count > 0;
        var headers = hasHeaders ? Row(table.Headers.Select(header => HeaderCell("col", header))) : string.Empty;
        var rows = table.Rows.Select(row => Row(hasHeaders
            ? row.Select(DataCell)
            : [HeaderCell("row", row[0]), .. row.Skip(1).Select(DataCell)]));

        return $"""<table style="width:100%;margin:0 0 12px;border-collapse:collapse">{headers}{string.Concat(rows)}</table>""";
    }

    private static string Row(IEnumerable<string> cells) => $"<tr>{string.Concat(cells)}</tr>\n";

    private static string HeaderCell(string scope, string text) =>
        $"""<th scope="{scope}" style="{Cell};color:#4c616b;font-weight:500">{Encode(text)}</th>""";

    private static string DataCell(string text) => $"""<td style="{Cell}">{Encode(text)}</td>""";

    private static string Encode(string text) => s_encoder.Encode(text);
}
