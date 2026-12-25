namespace Secuvara.Domain.Sensors;

/// <summary>Whether a machine refuses the addresses that somebody blocked.</summary>
public enum BlockingState
{
    /// <summary>Nobody allowed it on that machine, which is how it starts.</summary>
    NotAllowed,
    Working,

    /// <summary>There is no firewall, or it is turned off.</summary>
    NoFirewall,
    Failed,
}
