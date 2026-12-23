namespace Secuvara.Cli.Commands;

internal static class Layout
{
    public static string Lines(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);

    public static string Table(IReadOnlyList<string[]> rows)
    {
        var widths = Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => row[column].Length)).ToList();

        return Lines(rows.Select(row => string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd()));
    }
}
