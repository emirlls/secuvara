using System.Buffers;
using System.Globalization;
using System.Text;

namespace Secuvara.Domain.Web;

/// <summary>Undoes the ways in which an attack is disguised, so that one pattern finds all of them.</summary>
internal static class UrlText
{
    // Attackers encode twice to get past a filter. More than three times is not seen in practice.
    private const int MaxRounds = 3;

    /// <summary>Returns the decoded text in lower case.</summary>
    public static string Decode(string text)
    {
        for (var i = 0; i < MaxRounds && text.Contains('%', StringComparison.Ordinal); i++)
        {
            var decoded = DecodeOnce(text);

            if (decoded == text)
            {
                break;
            }

            text = decoded;
        }

        return text.ToLowerInvariant();
    }

    /// <summary>Replaces SQL comments, which attackers use instead of spaces.</summary>
    public static string WithoutComments(string text)
    {
        var result = new StringBuilder(text.Length);
        var position = 0;

        while (text.IndexOf("/*", position, StringComparison.Ordinal) is >= 0 and var start
            && text.IndexOf("*/", start + 2, StringComparison.Ordinal) is >= 0 and var end)
        {
            result.Append(text, position, start - position).Append(' ');
            position = end + 2;
        }

        return result.Append(text, position, text.Length - position).ToString();
    }

    private static string DecodeOnce(string text)
    {
        var bytes = new ArrayBufferWriter<byte>(text.Length);

        for (var i = 0; i < text.Length;)
        {
            if (TryReadByte(text, i, out var value))
            {
                i += 3;

                // C0 and C1 are never valid in UTF-8, but careless decoders accept "%c0%ae" as a dot.
                if (value is 0xC0 or 0xC1 && TryReadByte(text, i, out var next))
                {
                    value = (byte)(((value & 0x1F) << 6) | (next & 0x3F));
                    i += 3;
                }

                bytes.Write([value]);
                continue;
            }

            var length = text.IndexOf('%', i + 1) is >= 0 and var end ? end - i : text.Length - i;
            Encoding.UTF8.GetBytes(text.AsSpan(i, length), bytes);
            i += length;
        }

        return Encoding.UTF8.GetString(bytes.WrittenSpan);
    }

    private static bool TryReadByte(string text, int position, out byte value)
    {
        value = 0;

        return position + 2 < text.Length
            && text[position] == '%'
            && byte.TryParse(text.AsSpan(position + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }
}
