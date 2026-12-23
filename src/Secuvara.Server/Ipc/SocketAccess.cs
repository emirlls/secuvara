using System.Net.Sockets;
using System.Runtime.Versioning;

namespace Secuvara.Server.Ipc;

/// <summary>
/// Protects the socket through its directory. Permissions on the socket itself can only be set
/// after it exists, which would leave a moment where others could connect.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static class SocketAccess
{
    private const UnixFileMode OwnerOnly =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static void Prepare(string socketPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(socketPath))!;

        Directory.CreateDirectory(directory, OwnerOnly);

        if ((File.GetUnixFileMode(directory) & ~OwnerOnly) != UnixFileMode.None)
        {
            throw new InsecureSocketDirectoryException(directory);
        }

        if (File.Exists(socketPath))
        {
            RemoveStaleSocket(socketPath);
        }
    }

    private static void RemoveStaleSocket(string socketPath)
    {
        using var probe = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        try
        {
            probe.Connect(new UnixDomainSocketEndPoint(socketPath));
        }
        catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionRefused)
        {
            File.Delete(socketPath);
            return;
        }

        throw new IOException($"Another server is already listening on '{socketPath}'.");
    }
}
