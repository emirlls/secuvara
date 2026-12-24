using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Secuvara.Contracts;

/// <summary>The system, administrators and the account the program runs as. Nobody else.</summary>
[SupportedOSPlatform("windows")]
public static class TrustedAccounts
{
    public static bool IsOwnerOf(string path) =>
        new FileInfo(path).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))
            is SecurityIdentifier owner && Get().Contains(owner);

    /// <summary>
    /// Whether an administrator or the installed service created the pipe. Everybody can create one
    /// with the name of the server while it is not running, and would then receive passwords.
    /// </summary>
    public static bool IsOwnerOf(PipeStream pipe) =>
        pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner
        && IsTrusted(owner);

    /// <summary>Whether this is one of the accounts above, or the one that the installed server uses.</summary>
    public static bool IsTrusted(SecurityIdentifier account) => Get().Contains(account) || account == ServerAccount;

    /// <summary>The account that Windows creates for the service of the server. Null if it is not installed.</summary>
    private static SecurityIdentifier? ServerAccount
    {
        get
        {
            try
            {
                return (SecurityIdentifier)new NTAccount("NT SERVICE", ServiceNames.WindowsServer)
                    .Translate(typeof(SecurityIdentifier));
            }
            catch (IdentityNotMappedException)
            {
                return null;
            }
        }
    }

    public static IReadOnlySet<SecurityIdentifier> Get()
    {
        using var serviceAccount = WindowsIdentity.GetCurrent();

        return new HashSet<SecurityIdentifier>
        {
            new(WellKnownSidType.LocalSystemSid, domainSid: null),
            new(WellKnownSidType.BuiltinAdministratorsSid, domainSid: null),
            serviceAccount.User!,
        };
    }
}
