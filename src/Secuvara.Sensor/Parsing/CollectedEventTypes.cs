namespace Secuvara.Sensor.Parsing;

/// <summary>Event types that are part of the contract with the server.</summary>
internal static class CollectedEventTypes
{
    public const string AuthenticationFailure = "auth.failure";
    public const string AuthenticationSuccess = "auth.success";
    public const string LogCleared = "log.cleared";
    public const string WebRequest = "http.request";
}
