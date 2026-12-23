using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using Secuvara.Contracts;

namespace Secuvara.Server.Ipc;

[SupportedOSPlatform("windows")]
internal static class PipeAccess
{
    public static PipeSecurity CreateSecurity()
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        foreach (var account in TrustedAccounts.Get())
        {
            security.AddAccessRule(
                new PipeAccessRule(account, PipeAccessRights.FullControl, AccessControlType.Allow));
        }

        return security;
    }
}
