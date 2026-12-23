namespace Secuvara.Sensor.Parsing;

/// <summary>A record from a log, reduced to what detection needs.</summary>
public sealed record CollectedEvent(
    string Type, DateTimeOffset OccurredAtUtc, string SourceRef, string? SourceIp, string? User, string Excerpt);
