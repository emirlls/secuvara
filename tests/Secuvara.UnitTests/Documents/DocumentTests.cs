using Secuvara.Application.Documents;

namespace Secuvara.UnitTests.Documents;

public sealed class DocumentTests
{
    private const string Hostile = "<script>alert(1)</script>\"'&";

    [Fact]
    public void Html_shows_hostile_text_as_text_in_every_kind_of_block()
    {
        var html = HtmlFormat.Write(new Document(Hostile, Hostile, [
            new Heading(Hostile),
            new Paragraph(Hostile),
            new Paragraph(Hostile, IsWarning: true),
            new Bullets([Hostile]),
            new Table([Hostile], [[Hostile]]),
            new Link(Hostile, new Uri("https://example.com/?a=\"><script>")),
        ]));

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"'&", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_loads_nothing_from_elsewhere()
    {
        var html = HtmlFormat.Write(new Document("Title", "en", [new Paragraph("text")]));

        Assert.DoesNotContain("src=", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<link", html, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Plain_text_contains_everything()
    {
        var text = TextFormat.Write(new Document("Title", "en", [
            new Heading("Heading"),
            new Paragraph("Paragraph"),
            new Bullets(["One", "Two"]),
            new Table(["A", "B"], [["1", "2"], ["3", "4"]]),
            new Table([], [["Severity", "High"]]),
            new Link("Open", new Uri("https://example.com/")),
        ]));

        Assert.Equal(
            """
            Title

            Heading
            -------

            Paragraph

            - One
            - Two

            A: 1, B: 2
            A: 3, B: 4

            Severity: High

            Open: https://example.com/

            """.ReplaceLineEndings("\n"),
            text);
    }
}
