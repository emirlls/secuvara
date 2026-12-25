using Secuvara.Domain.Detection;

namespace Secuvara.Domain.Notifications;

/// <summary>Decides what is worth interrupting somebody for.</summary>
internal static class NoticePolicy
{
    /// <summary>
    /// More alerts in an incident that somebody knows about are not worth another notice, unless it
    /// becomes critical.
    /// </summary>
    /// <param name="wanted">The least serious incidents to hear about, or null for none.</param>
    /// <param name="severity">How serious the incident is now.</param>
    /// <param name="before">How serious it was before, or null when it was opened or opened again.</param>
    public static bool IsWorthNotice(Severity? wanted, Severity severity, Severity? before) =>
        severity >= wanted
        && (before is null || before < wanted || (severity == Severity.Critical && before < Severity.Critical));
}
