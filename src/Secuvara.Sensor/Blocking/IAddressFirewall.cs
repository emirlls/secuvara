using System.Net;

namespace Secuvara.Sensor.Blocking;

/// <summary>The firewall of the operating system.</summary>
public interface IAddressFirewall
{
    /// <summary>
    /// Refuses everything from these addresses, and nothing else that an earlier call refused.
    /// Rules that somebody else made stay as they are.
    /// </summary>
    /// <exception cref="NoFirewallException">There is no firewall that would obey.</exception>
    Task ApplyAsync(IReadOnlyList<BlockedAddress> blocked, CancellationToken cancellationToken);
}

/// <param name="Address">Whom to refuse.</param>
/// <param name="Remaining">How long.</param>
public sealed record BlockedAddress(IPAddress Address, TimeSpan Remaining);

public sealed class NoFirewallException(string message) : Exception(message);
