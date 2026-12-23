using System.Text;

namespace Secuvara.Application.Documents;

/// <summary>Writes tables for spreadsheets.</summary>
public static class Csv
{
    public static string Write(char separator, IEnumerable<IReadOnlyList<string>> rows)
    {
        var text = new StringBuilder();

        foreach (var row in rows)
        {
            text.AppendJoin(separator, row.Select(cell => Quote(Disarm(cell), separator))).Append("\r\n");
        }

        return text.ToString();
    }

    // Spreadsheets run cells that start like this as formulas, and attackers choose some of the text.
    private static string Disarm(string cell) => cell is ['=' or '+' or '-' or '@' or '\t' or '\r' or '\n', ..] ? $"'{cell}" : cell;

    private static string Quote(string cell, char separator) =>
        cell.AsSpan().ContainsAny([separator, '"', '\r', '\n']) ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
}
