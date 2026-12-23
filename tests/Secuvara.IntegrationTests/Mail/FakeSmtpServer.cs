using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using MimeKit;

namespace Secuvara.IntegrationTests.Mail;

/// <summary>A small mail server that remembers what it got. Speaks just enough SMTP for the tests.</summary>
internal sealed class FakeSmtpServer : IAsyncDisposable
{
    public const string User = "alerts@example.com";
    public const string Password = "Gizli-şifre-7Qx!";

    private readonly TcpListener[] _listeners;
    private readonly CancellationTokenSource _stop = new();
    private readonly X509Certificate2 _certificate;
    private readonly Task _accepting;

    /// <param name="port">Zero for any free port.</param>
    /// <param name="name">The name in the certificate.</param>
    public FakeSmtpServer(int port = 0, string name = "localhost")
    {
        (Authority, _certificate) = CreateCertificates(name);

        // Clients that ask for "localhost" try both addresses, and the first can take seconds to fail.
        var first = new TcpListener(IPAddress.Loopback, port);
        first.Start();
        Port = ((IPEndPoint)first.LocalEndpoint).Port;
        var second = new TcpListener(IPAddress.IPv6Loopback, Port);
        second.Start();
        _listeners = [first, second];
        _accepting = Task.WhenAll(_listeners.Select(AcceptAsync));
    }

    public int Port { get; }

    /// <summary>The certificate that signed the one of the server, as a PEM file.</summary>
    public string Authority { get; }

    public bool OffersEncryption { get; init; } = true;

    /// <summary>Answers to use instead of accepting, by the start of the command.</summary>
    public ConcurrentDictionary<string, string> Refusals { get; } = new();

    public ConcurrentQueue<MimeMessage> Mails { get; } = new();

    /// <summary>Every command that arrived before the connection was encrypted.</summary>
    public ConcurrentQueue<string> ReadableCommands { get; } = new();

    public async Task<MimeMessage> WaitForMailAsync(Func<MimeMessage, bool> isWanted)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        while (true)
        {
            if (Mails.FirstOrDefault(isWanted) is { } mail)
            {
                return mail;
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        await _stop.CancelAsync();
        Array.ForEach(_listeners, listener => listener.Stop());
        await _accepting;
        _certificate.Dispose();
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        List<Task> sessions = [];

        try
        {
            while (true)
            {
                sessions.Add(ServeAsync(await listener.AcceptTcpClientAsync(_stop.Token)));
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException)
        {
        }

        await Task.WhenAll(sessions);
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var connection = client;

        try
        {
            await ServeAsync(connection.GetStream());
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException
            or System.Security.Authentication.AuthenticationException)
        {
            // The client left, for example because it does not trust the certificate.
        }
    }

    private async Task ServeAsync(Stream stream)
    {
        var isEncrypted = false;
        var isSignedIn = false;
        await WriteAsync(stream, "220 test");

        while (await ReadLineAsync(stream) is { } line)
        {
            if (!isEncrypted)
            {
                ReadableCommands.Enqueue(line);
            }

            var command = line.Split(' ')[0].ToUpperInvariant();

            if (Refusals.FirstOrDefault(refusal => line.StartsWith(refusal.Key, StringComparison.OrdinalIgnoreCase)) is { Value: { } answer })
            {
                await WriteAsync(stream, answer);
                continue;
            }

            switch (command)
            {
                case "EHLO":
                    await WriteAsync(stream, isEncrypted ? "250-test\r\n250 AUTH PLAIN"
                        : OffersEncryption ? "250-test\r\n250 STARTTLS" : "250 test");
                    break;
                case "STARTTLS":
                    await WriteAsync(stream, "220 go ahead");
                    var encrypted = new SslStream(stream);
                    await encrypted.AuthenticateAsServerAsync(_certificate);
                    stream = encrypted;
                    isEncrypted = true;
                    break;
                case "AUTH":
                    var parts = Encoding.UTF8.GetString(Convert.FromBase64String(line.Split(' ')[2])).Split('\0');
                    isSignedIn = parts is [_, User, Password];
                    await WriteAsync(stream, isSignedIn ? "235 welcome" : $"535 '{parts[^1]}' is wrong");
                    break;
                case "DATA":
                    await WriteAsync(stream, "354 go ahead");
                    Mails.Enqueue(await ReadMailAsync(stream));
                    await WriteAsync(stream, "250 accepted");
                    break;
                case "QUIT":
                    await WriteAsync(stream, "221 bye");
                    return;
                default:
                    await WriteAsync(stream, "250 ok");
                    break;
            }
        }
    }

    private async Task<MimeMessage> ReadMailAsync(Stream stream)
    {
        var text = new StringBuilder();

        while (await ReadLineAsync(stream) is { } line && line != ".")
        {
            text.Append(line.StartsWith('.') ? line[1..] : line).Append("\r\n");
        }

        using var content = new MemoryStream(Encoding.UTF8.GetBytes(text.ToString()));
        return await MimeMessage.LoadAsync(content, _stop.Token);
    }

    // Reads single bytes, because encryption may start right after a line.
    private async Task<string?> ReadLineAsync(Stream stream)
    {
        List<byte> line = [];
        var buffer = new byte[1];

        while (await stream.ReadAsync(buffer, _stop.Token) > 0)
        {
            if (buffer[0] == '\n')
            {
                return Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
            }

            line.Add(buffer[0]);
        }

        return null;
    }

    private async Task WriteAsync(Stream stream, string line) =>
        await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\r\n"), _stop.Token);

    private static (string Authority, X509Certificate2 Certificate) CreateCertificates(string name)
    {
        var (from, to) = (DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        using var authorityKey = RSA.Create(2048);
        var authorityRequest = new CertificateRequest(
            "CN=Test authority", authorityKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        authorityRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var authority = authorityRequest.CreateSelfSigned(from, to);

        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var signed = request.Create(authority, from, to, [1, 2, 3, 4]);
        using var certificate = signed.CopyWithPrivateKey(key);

        // Windows cannot use a key that only exists in memory.
        return (
            authority.ExportCertificatePem(),
            X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null));
    }
}
