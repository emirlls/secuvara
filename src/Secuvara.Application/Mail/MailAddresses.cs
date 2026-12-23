using System.Net.Mail;

namespace Secuvara.Application.Mail;

public static class MailAddresses
{
    private const int MaxLength = 254;

    /// <summary>Returns the address in lower case, or null when the text is not just one address.</summary>
    public static string? Parse(string text)
    {
        text = text.Trim();

        return text.Length <= MaxLength
            && !text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '"' or ',' or ';' or '<' or '>')
            && MailAddress.TryCreate(text, out var address)
            && address.Address == text
                ? text.ToLowerInvariant()
                : null;
    }
}
