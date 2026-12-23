using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Secuvara.Application.Settings;

namespace Secuvara.UnitTests.Settings;

public sealed class MailSettingsTests
{
    [Theory]
    [InlineData("smtp.host", "mail.example.com")]
    [InlineData("smtp.host", "192.168.1.5")]
    [InlineData("smtp.host", "")]
    [InlineData("smtp.port", "465")]
    [InlineData("smtp.security", "tls")]
    [InlineData("smtp.user", "alerts@example.com")]
    [InlineData("smtp.senderName", "Güvenlik")]
    [InlineData("smtp.senderAddress", "alerts@example.com")]
    [InlineData("mail.hourlyLimit", "5")]
    [InlineData("mail.digestHour", "0")]
    public void Accepts_values(string key, string value)
    {
        var definition = SettingDefinition.Find(key)!;

        Assert.Equal(value, definition.Get(definition.Change(new PanelSettings(), value)!));
    }

    [Theory]
    [InlineData("smtp.host", "mail.example.com:25")]
    [InlineData("smtp.host", "https://mail.example.com")]
    [InlineData("smtp.port", "0")]
    [InlineData("smtp.port", "65536")]
    [InlineData("smtp.security", "auto")]
    [InlineData("smtp.user", "a\nb")]
    [InlineData("smtp.senderName", "a\r\nBcc: x@example.com")]
    [InlineData("smtp.senderAddress", "nobody")]
    [InlineData("smtp.certificateAuthority", "nonsense")]
    [InlineData("mail.hourlyLimit", "0")]
    [InlineData("mail.digestHour", "24")]
    public void Refuses_values(string key, string value) =>
        Assert.Null(SettingDefinition.Find(key)!.Change(new PanelSettings(), value));

    [Fact]
    public void A_certificate_can_be_pasted_as_a_file_and_never_keeps_a_private_key()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = new CertificateRequest("CN=Test", key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var definition = SettingDefinition.Find("smtp.certificateAuthority")!;

        var settings = definition.Change(
            new PanelSettings(), key.ExportPkcs8PrivateKeyPem() + "\n" + certificate.ExportCertificatePem())!;
        var saved = definition.Get(settings);

        Assert.Equal(Convert.ToBase64String(certificate.RawData), saved);
        Assert.Equal(saved, definition.Get(definition.Change(new PanelSettings(), saved)!));
        Assert.Equal($"SHA-256 {certificate.GetCertHashString(HashAlgorithmName.SHA256)}", definition.Describe(settings));
    }
}
