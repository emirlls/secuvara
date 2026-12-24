using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;

namespace Secuvara.Contracts.Remote;

/// <summary>
/// What a person carries from the server to a machine that shall join. It proves the sensor to the
/// server, and the server to the sensor.
/// </summary>
/// <param name="Secret">Known to the server only until it is used.</param>
/// <param name="ServerFingerprint">The certificate that the server must have.</param>
public sealed record JoinCode(byte[] Secret, string ServerFingerprint)
{
    private const int SecretBytes = 16;

    public static bool TryParse(string text, [NotNullWhen(true)] out JoinCode? code)
    {
        code = null;
        var trimmed = text.Trim();

        if (!Base64Url.IsValid(trimmed, out var length) || length != SecretBytes + PinnedCertificate.FingerprintBytes)
        {
            return false;
        }

        var bytes = Base64Url.DecodeFromChars(trimmed);
        code = new JoinCode(bytes[..SecretBytes], Convert.ToHexString(bytes.AsSpan(SecretBytes)));
        return true;
    }

    public override string ToString() =>
        Base64Url.EncodeToString([.. Secret, .. Convert.FromHexString(ServerFingerprint)]);
}
