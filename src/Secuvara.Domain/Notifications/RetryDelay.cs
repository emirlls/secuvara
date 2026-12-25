namespace Secuvara.Domain.Notifications;

/// <summary>Tries again soon at first, and then less and less often.</summary>
public static class RetryDelay
{
    private static readonly TimeSpan[] s_delays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1),
    ];

    /// <param name="attempts">How many attempts have failed, at least one.</param>
    public static TimeSpan After(int attempts) => s_delays[Math.Min(attempts, s_delays.Length) - 1];
}
