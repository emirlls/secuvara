using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Secuvara.Server.Storage;

/// <summary>A directory that only the server, and administrators on Windows, can open.</summary>
internal static class PrivateDirectory
{
    private const UnixFileMode OwnerOnly =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static void Prepare(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            PrepareOnWindows(path);
        }
        else
        {
            PrepareOnUnix(path);
        }
    }

    [SupportedOSPlatform("windows")]
    public static bool IsOwnedByTrustedAccount(string path) =>
        new FileInfo(path).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))
            is SecurityIdentifier owner && TrustedAccounts.Get().Contains(owner);

    [UnsupportedOSPlatform("windows")]
    private static void PrepareOnUnix(string path)
    {
        Directory.CreateDirectory(path, OwnerOnly);

        if ((File.GetUnixFileMode(path) & ~OwnerOnly) != UnixFileMode.None)
        {
            throw new InsecureDirectoryException(path);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void PrepareOnWindows(string path)
    {
        var accounts = TrustedAccounts.Get();
        var directory = new DirectoryInfo(path);

        directory.Create();

        // An owner can always change the permissions back, so it must be somebody we trust. By
        // default every user may create directories where the data is stored.
        if (!IsOwnedByTrustedAccount(path))
        {
            throw new InsecureDirectoryException(path);
        }

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        foreach (var account in accounts)
        {
            security.AddAccessRule(new FileSystemAccessRule(
                account,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }

        directory.SetAccessControl(security);
    }
}
