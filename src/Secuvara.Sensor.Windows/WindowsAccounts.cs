using System.Security.Principal;

namespace Secuvara.Sensor.Windows;

internal static class WindowsAccounts
{
    /// <summary>Returns the name of a person or a website, or null for accounts of Windows itself.</summary>
    public static string? FindPerson(string sid) => FindPerson(new SecurityIdentifier(sid));

    public static string? FindPerson(IdentityReference? identity)
    {
        // Accounts of the machine or a domain, and those that IIS creates for its application pools
        var isPerson = identity is SecurityIdentifier sid
            && (sid.AccountDomainSid is not null || sid.Value.StartsWith("S-1-5-82-", StringComparison.Ordinal));

        return isPerson ? FindName(identity!.Value) : null;
    }

    public static string? FindName(string sid)
    {
        try
        {
            return new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
        }
        catch (Exception exception) when (exception is IdentityNotMappedException or ArgumentException or SystemException)
        {
            // The account was deleted, or its domain is not reachable.
            return null;
        }
    }
}
