using System.Diagnostics;

namespace Secuvara.Application.Documents;

/// <summary>Writes plain text for mail programs that do not show HTML.</summary>
public static class TextFormat
{
    public static string Write(Document document) =>
        string.Join("\n\n", [document.Title, .. document.Blocks.Select(Write)]) + "\n";

    private static string Write(Block block) => block switch
    {
        Heading heading => $"{heading.Text}\n{new string('-', heading.Text.Length)}",
        Paragraph paragraph => paragraph.Text,
        Bullets bullets => string.Join('\n', bullets.Items.Select(item => $"- {item}")),
        Table table => string.Join('\n', table.Rows.Select(row => Write(table.Headers, row))),
        Link link => $"{link.Text}: {link.Address.AbsoluteUri}",
        _ => throw new UnreachableException(),
    };

    private static string Write(IReadOnlyList<string> headers, IReadOnlyList<string> row) => headers.Count == 0
        ? string.Join(": ", row)
        : string.Join(", ", headers.Zip(row, (header, cell) => $"{header}: {cell}"));
}
