using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Secuvara.Sensor.Parsing;

public sealed record JournalEntry(string Cursor, DateTimeOffset TimeUtc, string Message);

/// <summary>Reads one line of <c>journalctl --output=json</c>.</summary>
public static class JournalEntryParser
{
    public static JournalEntry Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var microseconds = long.Parse(
                root.GetProperty("__REALTIME_TIMESTAMP").GetString()!, CultureInfo.InvariantCulture);

            return new JournalEntry(
                root.GetProperty("__CURSOR").GetString()!,
                DateTimeOffset.UnixEpoch.AddMicroseconds(microseconds),
                root.TryGetProperty("MESSAGE", out var message) ? ReadMessage(message) : string.Empty);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException("The journal entry is not in the expected format.", exception);
        }
    }

    private static string ReadMessage(JsonElement message) => message.ValueKind switch
    {
        JsonValueKind.String => message.GetString()!,
        JsonValueKind.Array => Encoding.UTF8.GetString([.. message.EnumerateArray().Select(item => item.GetByte())]),
        _ => string.Empty,
    };
}
