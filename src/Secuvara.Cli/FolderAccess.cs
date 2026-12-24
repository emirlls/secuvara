using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Secuvara.Cli;

/// <summary>Finds out who can open the folders of Secuvara besides administrators and its services.</summary>
internal static class FolderAccess
{
    // The number stands for the generic rights to do everything and to write, which rules for new files may contain.
    [SupportedOSPlatform("windows")]
    private const FileSystemRights Changes = FileSystemRights.WriteData | FileSystemRights.AppendData
        | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions
        | FileSystemRights.TakeOwnership | (FileSystemRights)0x50000000;

    private const UnixFileMode OtherWrite = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;

    private const UnixFileMode Other = OtherWrite | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    /// <summary>Returns the first account that can do more than it should, or null.</summary>
    /// <param name="path">An existing folder.</param>
    /// <param name="mayRead">Whether others may read, but not change anything.</param>
    /// <exception cref="UnauthorizedAccessException">The caller may not see the permissions.</exception>
    public static string? FindStranger(string path, bool mayRead) => OperatingSystem.IsWindows()
        ? FindOnWindows(path, mayRead)
        : FindOnUnix(path, mayRead);

    [SupportedOSPlatform("windows")]
    private static string? FindOnWindows(string path, bool mayRead)
    {
        var security = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);

        if (security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner && !IsTrusted(owner))
        {
            return Name(owner);
        }

        return security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Where(rule => rule.AccessControlType == AccessControlType.Allow
                && (!mayRead || (rule.FileSystemRights & Changes) != 0))
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .Where(account => !IsTrusted(account))
            .Select(Name)
            .FirstOrDefault();
    }

    // Whoever creates a file there already has to be trusted.
    [SupportedOSPlatform("windows")]
    private static bool IsTrusted(SecurityIdentifier account) =>
        account.IsWellKnown(WellKnownSidType.CreatorOwnerSid) || Contracts.TrustedAccounts.IsTrusted(account);

    [SupportedOSPlatform("windows")]
    private static string Name(SecurityIdentifier account)
    {
        try
        {
            return account.Translate(typeof(NTAccount)).Value;
        }
        catch (IdentityNotMappedException)
        {
            return account.Value;
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static string? FindOnUnix(string path, bool mayRead)
    {
        var tooMuch = File.GetUnixFileMode(path) & (mayRead ? OtherWrite : Other);

        return tooMuch == UnixFileMode.None ? null : $"{tooMuch}";
    }
}
