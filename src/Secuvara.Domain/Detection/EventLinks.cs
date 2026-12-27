using Secuvara.Domain.Events;
using Secuvara.Domain.Web;

namespace Secuvara.Domain.Detection;

/// <summary>
/// What connects an event to others: where it came from, which account acted, and which file it is
/// about. Events with a common link are told as one story.
/// </summary>
public static class EventLinks
{
    private const string AddressPrefix = "ip:";

    /// <summary>In these events the account really did something, instead of only being named.</summary>
    private static readonly HashSet<string> s_actions =
    [
        EventTypes.AuthenticationSuccess,
        EventTypes.LogCleared,
        EventTypes.AdministratorAdded,
        EventTypes.ServiceAdded,
        EventTypes.TaskAdded,
        EventTypes.AutorunAdded,
        EventTypes.SshKeyAdded,
        EventTypes.LibraryPreloaded,
        EventTypes.WmiConsumerAdded,
        EventTypes.CredentialsRead,
        EventTypes.WebServerShell,
        EventTypes.ScriptUploaded,
    ];

    public static IReadOnlyList<string> Of(SecurityEvent securityEvent) =>
        [.. new[] { Origin(securityEvent), Account(securityEvent), File(securityEvent) }.OfType<string>()];

    public static string? Address(SecurityEvent securityEvent) =>
        securityEvent.SourceIp is { } address ? AddressPrefix + address : null;

    /// <summary>Returns the addresses among some links.</summary>
    public static IReadOnlyList<string> FindAddresses(IEnumerable<string> links) =>
        [.. links.Where(link => link.StartsWith(AddressPrefix, StringComparison.Ordinal))
            .Select(link => link[AddressPrefix.Length..])];

    public static string? Account(SecurityEvent securityEvent)
    {
        if (securityEvent.User is not { Length: > 0 } user || !s_actions.Contains(securityEvent.Type))
        {
            return null;
        }

        // Some logs name the domain and some do not.
        return $"user:{securityEvent.Host}:{user[(user.LastIndexOf('\\') + 1)..].ToLowerInvariant()}";
    }

    /// <summary>
    /// Returns where the event came from. An address that moved is only the same one elsewhere if it
    /// moved to the same hardware: half of all networks have a gateway at 192.168.1.1.
    /// </summary>
    private static string? Origin(SecurityEvent securityEvent) =>
        securityEvent is
        {
            Type: EventTypes.GatewayChanged or EventTypes.AddressChanged, SourceIp: { } address, Target: { } hardware,
        }
            ? $"arp:{address}|{hardware}"
            : Address(securityEvent);

    private static string? File(SecurityEvent securityEvent) =>
        securityEvent.File is { } file && UploadedScript.FindName(file) is { } name
            ? $"file:{securityEvent.Host}:{name}"
            : null;
}
