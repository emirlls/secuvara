namespace Secuvara.Cli.Commands;

internal static class Layout
{
    private const int MaxCellLength = 80;

    public static string Lines(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);

    /// <summary>Shortens a value that would make a table unreadable, such as a certificate.</summary>
    public static string Shorten(string value) =>
        value.Length <= MaxCellLength ? value : $"{value.AsSpan(0, MaxCellLength - 3)}...";

    public static string Table(IReadOnlyList<string[]> rows)
    {
        var widths = Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => row[column].Length)).ToList();

        return Lines(rows.Select(row => string.Join("  ", row.Select((cell, i) => cell.PadRight(widths[i]))).TrimEnd()));
    }
}
