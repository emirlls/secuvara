using Secuvara.Domain.Events;

namespace Secuvara.UnitTests.Detection;

internal static class TestEvents
{
    public const string Attacker = "203.0.113.7";

    public static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static SecurityEvent Failure(double second, string? ip = Attacker, string? user = "root") =>
        Create(EventTypes.AuthenticationFailure, second, ip, user);

    public static SecurityEvent Success(double second, string? ip = Attacker, string? user = "root") =>
        Create(EventTypes.AuthenticationSuccess, second, ip, user);

    public static SecurityEvent Create(string type, double second, string? ip = null, string? user = null, string? target = null) => new()
    {
        Id = Guid.NewGuid(),
        Type = type,
        OccurredAtUtc = Start.AddSeconds(second),
        ObservedAtUtc = Start.AddSeconds(second),
        Source = "test",
        SourceRef = Guid.NewGuid().ToString(),
        Host = "server-1",
        SourceIp = ip,
        User = user,
        Target = target,
    };
}
