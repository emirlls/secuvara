using System.Runtime.Versioning;
using System.Security.Principal;

namespace Secuvara.Server;

/// <summary>The system, administrators and the account the server runs as. Nobody else.</summary>
[SupportedOSPlatform("windows")]
internal static class TrustedAccounts
{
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
