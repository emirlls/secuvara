namespace Secuvara.Application.Users;

/// <summary>How long an account refuses everything after wrong passwords or codes.</summary>
public static class SignInDelay
{
    /// <summary>People mistype. Only what comes after that has to wait.</summary>
    public const int FreeFailures = 4;

    /// <summary>Longer delays would mostly help those who want to keep somebody else out.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);

    /// <summary>After this time without a failure, counting starts again.</summary>
    public static readonly TimeSpan ForgottenAfter = TimeSpan.FromDays(1);

    private static readonly TimeSpan s_first = TimeSpan.FromMinutes(1);

    /// <param name="failures">The failures since the last successful sign-in.</param>
    public static TimeSpan After(int failures)
    {
        if (failures <= FreeFailures)
        {
            return TimeSpan.Zero;
        }

        var delay = s_first * Math.Pow(2, Math.Min(failures - FreeFailures - 1, 10));
        return delay < Longest ? delay : Longest;
    }
}
