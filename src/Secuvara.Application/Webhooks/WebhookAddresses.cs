namespace Secuvara.Application.Webhooks;

public static class WebhookAddresses
{
    private const int MaxLength = 2048;

    /// <summary>
    /// Returns null when the text is not an address to post to. Only a program on this machine may
    /// be reached without encryption.
    /// </summary>
    public static Uri? Parse(string text)
    {
        text = text.Trim();

        return text.Length <= MaxLength
            && Uri.TryCreate(text, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
            && address.UserInfo.Length == 0
                ? address
                : null;
    }
}
