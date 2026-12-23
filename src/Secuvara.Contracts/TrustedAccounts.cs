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
