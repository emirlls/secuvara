namespace Secuvara.Application.Settings;

/// <summary>Something outside that somebody gave a name and an address, such as a webhook.</summary>
public static class RemoteEndpoint
{
    private const int MaxNameLength = 63;
    private const int MaxAddressLength = 2048;

    /// <summary>
    /// Returns null when the text is not an address to connect to. Only a program on this machine
    /// may be reached without encryption.
    /// </summary>
    public static Uri? ParseAddress(string text)
    {
        text = text.Trim();

        return text.Length <= MaxAddressLength
            && Uri.TryCreate(text, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback))
            && address.UserInfo.Length == 0
                ? address
                : null;
    }

    /// <summary>Accepts what can be part of an address of the panel.</summary>
    public static bool IsValidName(string name) =>
        name.Length is > 0 and <= MaxNameLength
        && char.IsLetterOrDigit(name[0])
        && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.');
}
