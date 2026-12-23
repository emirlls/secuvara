namespace Secuvara.Domain.Events;

public static class EventTypes
{
    public const string AuthenticationFailure = "auth.failure";
    public const string AuthenticationSuccess = "auth.success";
    public const string LogCleared = "log.cleared";

    /// <summary>Raised by the server itself when it can no longer see what it should.</summary>
    public const string VisibilityLost = "visibility.lost";
}
