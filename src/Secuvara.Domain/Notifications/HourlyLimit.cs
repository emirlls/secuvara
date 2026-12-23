namespace Secuvara.Domain.Notifications;

/// <summary>Keeps a flood of incidents from becoming a flood of mail.</summary>
public static class HourlyLimit
{
    /// <summary>
    /// Decides how many incidents get their own mail now, and how many share one. The last mail of
    /// the hour takes everything that is left. When there is none left, the incidents wait.
    /// </summary>
    public static (int Alone, int Combined) Divide(int waiting, int sentLastHour, int limit)
    {
        var free = limit - sentLastHour;

        return free <= 0 ? (0, 0)
            : waiting <= free ? (waiting, 0)
            : (free - 1, waiting - free + 1);
    }
}
