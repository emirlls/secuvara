namespace Secuvara.Sensor.Parsing;

/// <summary>A record from a log, reduced to what detection needs.</summary>
public sealed record CollectedEvent(
    string Type, DateTimeOffset OccurredAtUtc, string SourceRef, string? SourceIp, string? User, string Excerpt)
{
    /// <summary>What was aimed at or added, such as a port, an account or a service.</summary>
    public string? Target { get; init; }

    /// <summary>The path of the file the event is about.</summary>
    public string? File { get; init; }

    /// <summary>Set for web requests, which the server examines itself.</summary>
    public CollectedWebRequest? Web { get; init; }
}

/// <param name="Method">Such as GET.</param>
/// <param name="Target">The path and the parameters, still encoded.</param>
/// <param name="Status">The status code of the answer.</param>
/// <param name="UserAgent">What the client calls itself.</param>
/// <param name="ForwardedFor">The X-Forwarded-For header, when it is part of the log.</param>
public sealed record CollectedWebRequest(
    string Method, string Target, int Status, string? UserAgent, string? ForwardedFor);
