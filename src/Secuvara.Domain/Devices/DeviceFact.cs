namespace Secuvara.Domain.Devices;

/// <summary>What a message of a router or firewall says, reduced to what detection needs.</summary>
/// <param name="Type">One of <see cref="Events.EventTypes"/>.</param>
/// <param name="SourceIp">Who did it.</param>
/// <param name="User">The account, for a login.</param>
/// <param name="Port">Such as tcp/22, for a refused connection.</param>
public sealed record DeviceFact(string Type, string SourceIp, string? User = null, string? Port = null);
