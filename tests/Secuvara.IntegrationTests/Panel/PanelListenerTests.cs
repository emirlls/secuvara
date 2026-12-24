using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Secuvara.Contracts.Startup;
using Secuvara.Server.Panel;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelListenerTests : IDisposable
{
    private readonly TestEndpoint _test = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("scv-").FullName;

    public void Dispose()
    {
        _test.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("192.0.2.1")]
    public async Task The_server_does_not_start_on_the_network_without_a_certificate(string address) =>
        await Assert.ThrowsAsync<InvalidStartupFileException>(
            () => RunningServer.StartAsync(_test, new PanelOptions { Address = address, Port = 0 }));

    [Fact]
    public async Task With_a_certificate_the_panel_uses_https_and_secure_cookies()
    {
        var (certificate, key) = CreateCertificate();
        await using var server = await RunningServer.StartAsync(
            _test, new PanelOptions { Port = 0, CertificatePath = certificate, CertificateKeyPath = key });
        using var handler = new SocketsHttpHandler { UseCookies = false };
        using var expected = X509CertificateLoader.LoadCertificateFromFile(certificate);
        handler.SslOptions.RemoteCertificateValidationCallback =
            (_, actual, _, _) => actual?.GetCertHashString() == expected.GetCertHashString();
        using var client = new PanelClient(server, handler);

        using var response = await client.SendAsync(HttpMethod.Post, "/api/setup", new
        {
            setupCode = server.GetService<Application.Users.SetupCodes>().Create(),
            name = "admin",
            password = PanelClient.Password,
        });

        Assert.Equal(Uri.UriSchemeHttps, server.PanelAddress.Scheme);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_startup_file_is_read()
    {
        var path = WriteFile("""{ "panel": { "port": 9000, "hostNames": ["secuvara.example"] } }""");

        var options = StartupFile.Load(path);

        Assert.Equal(9000, options.Panel.Port);
        Assert.Equal(["secuvara.example"], options.Panel.HostNames);
        Assert.Equal("127.0.0.1", options.Panel.Address);
        Assert.Null(options.Sensors.GetAddress());
    }

    [Fact]
    public void The_startup_file_says_where_sensors_connect()
    {
        var sensors = StartupFile.Load(WriteFile("""{ "sensors": { "address": "10.0.0.5" } }""")).Sensors;

        Assert.Equal(IPAddress.Parse("10.0.0.5"), sensors.GetAddress());
        Assert.Equal(8471, sensors.Port);
    }

    [Fact]
    public void A_sensor_address_that_is_none_is_refused() =>
        Assert.Throws<InvalidStartupFileException>(
            () => new SensorListenerOptions { Address = "everywhere" }.GetAddress());

    [Theory]
    [InlineData("""{ "sensors": { "adress": "10.0.0.5" } }""")]
    [InlineData("""{ "panel": { "prot": 9000 } }""")]
    [InlineData("""{ "panel": { "port": "many" } }""")]
    [InlineData("{ nonsense")]
    public void A_startup_file_with_a_mistake_is_refused(string content) =>
        Assert.Throws<InvalidStartupFileException>(() => StartupFile.Load(WriteFile(content)));

    [Fact]
    public void A_missing_startup_file_means_the_defaults() =>
        Assert.Equal(PanelOptions.DefaultPort, StartupFile.Load(Path.Combine(_directory, "missing.json")).Panel.Port);

    private string WriteFile(string content)
    {
        var path = Path.Combine(_directory, "secuvara.json");
        File.WriteAllText(path, content);
        return path;
    }

    private (string Certificate, string Key) CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var paths = (Path.Combine(_directory, "certificate.pem"), Path.Combine(_directory, "key.pem"));
        File.WriteAllText(paths.Item1, certificate.ExportCertificatePem());
        File.WriteAllText(paths.Item2, key.ExportPkcs8PrivateKeyPem());
        return paths;
    }
}
