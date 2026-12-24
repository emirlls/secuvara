namespace Secuvara.Domain.Detection;

/// <summary>How many events in how many minutes it takes for an alert.</summary>
public sealed record RuleThreshold(int Count, int Minutes)
{
    public const int MinCount = 2;

    /// <summary>Every source needs memory for this many events.</summary>
    public const int MaxCount = 200;

    public const int MaxMinutes = 60;

    public bool IsValid => Count is >= MinCount and <= MaxCount && Minutes is >= 1 and <= MaxMinutes;
}
