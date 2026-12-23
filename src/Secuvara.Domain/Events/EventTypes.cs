namespace Secuvara.Domain.Events;

public static class EventTypes
{
    public const string AuthenticationFailure = "auth.failure";
    public const string AuthenticationSuccess = "auth.success";
    public const string LogCleared = "log.cleared";

    /// <summary>A program that introduces itself as a scanner.</summary>
    public const string WebScanner = "web.scanner";

    /// <summary>A request for an address that does not exist.</summary>
    public const string WebMissing = "web.missing";

    public const string WebInjection = "web.injection";
    public const string WebTraversal = "web.traversal";

    /// <summary>A successful answer for a file that should not be public.</summary>
    public const string WebExposure = "web.exposure";

    /// <summary>The gateway answers with a hardware address that nobody approved.</summary>
    public const string GatewayChanged = "arp.gateway-changed";

    /// <summary>Another address uses the hardware address of the gateway.</summary>
    public const string GatewayShared = "arp.gateway-shared";

    /// <summary>An address moved to other hardware.</summary>
    public const string AddressChanged = "arp.address-changed";

    /// <summary>Raised by the server itself when it can no longer see what it should.</summary>
    public const string VisibilityLost = "visibility.lost";
}
