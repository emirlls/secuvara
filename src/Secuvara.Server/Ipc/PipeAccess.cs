using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Secuvara.Server.Ipc;

[SupportedOSPlatform("windows")]
internal static class PipeAccess
{
    /// <summary>Allows the system, administrators and the account the server runs as. Nobody else.</summary>
    public static PipeSecurity CreateSecurity()
    {
        using var serviceAccount = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();

        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        Allow(security, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, domainSid: null));
        Allow(security, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, domainSid: null));
        Allow(security, serviceAccount.User!);

        return security;
    }

    private static void Allow(PipeSecurity security, SecurityIdentifier account) =>
        security.AddAccessRule(new PipeAccessRule(account, PipeAccessRights.FullControl, AccessControlType.Allow));
}
