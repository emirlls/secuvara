using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Secuvara.Contracts.Startup;

namespace Secuvara.Contracts.Remote;

/// <summary>
/// How the sensor of this machine reaches a server on another one. As long as the file exists, this
/// machine is watched from there.
/// </summary>
/// <param name="Server">Where the server listens.</param>
/// <param name="ServerFingerprint">The certificate that the server must have.</param>
/// <param name="Identity">The certificate of the sensor and its key, as PEM.</param>
public sealed record ServerConnection(ServerAddress Server, string ServerFingerprint, string Identity)
{
    private const string FileName = "sensor-connection.json";

    /// <summary>Next to the startup file, because only administrators may write there.</summary>
    public static string FindPath() => Path.Combine(Path.GetDirectoryName(StartupFileLocation.Find())!, FileName);

    /// <summary>Returns null when this machine did not join a server.</summary>
    /// <exception cref="InvalidDataException">The file cannot be trusted or is damaged.</exception>
    public static ServerConnection? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        if (!StartupFileLocation.IsTrusted(path))
        {
            throw new InvalidDataException($"'{path}' must belong to an administrator.");
        }

        try
        {
            var content = JsonSerializer.Deserialize<Content>(File.ReadAllBytes(path));

            if (content is not { ServerFingerprint: not null, Identity: not null }
                || !ServerAddress.TryParse(content.Server, out var server))
            {
                throw new InvalidDataException($"'{path}' is not complete.");
            }

            using var identity = PinnedCertificate.Load(content.Identity);
            return new ServerConnection(server, content.ServerFingerprint, content.Identity);
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException or ArgumentException)
        {
            throw new InvalidDataException($"'{path}' is damaged. {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Creates an empty file that only administrators can open, to be filled with <see cref="Save"/>.
    /// Doing this first shows whether it is possible before a code is used up.
    /// </summary>
    public static FileStream CreateFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileInfo(path).Create(
                FileMode.Create, FileSystemRights.Write | FileSystemRights.Synchronize, FileShare.None, bufferSize: 4096, FileOptions.None, CreateSecurity());
        }

        // Permissions only apply to files that are created.
        File.Delete(path);
        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        });
    }

    public void Save(Stream file) =>
        JsonSerializer.Serialize(file, new Content(Server.ToString(), ServerFingerprint, Identity));

    [SupportedOSPlatform("windows")]
    private static FileSecurity CreateSecurity()
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        foreach (var account in TrustedAccounts.Get())
        {
            security.AddAccessRule(new FileSystemAccessRule(
                account, FileSystemRights.FullControl, AccessControlType.Allow));
        }

        return security;
    }

    private sealed record Content(string? Server, string? ServerFingerprint, string? Identity);
}
