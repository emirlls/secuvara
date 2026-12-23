using Secuvara.Domain.Notifications;

namespace Secuvara.UnitTests.Notifications;

public sealed class HourlyLimitTests
{
    [Theory]
    [InlineData(3, 0, 10, 3, 0)] // Everything fits.
    [InlineData(10, 0, 10, 10, 0)]
    [InlineData(30, 0, 10, 9, 21)] // The last mail of the hour takes all that is left.
    [InlineData(5, 9, 10, 0, 5)]
    [InlineData(1, 9, 10, 1, 0)]
    [InlineData(5, 10, 10, 0, 0)] // Wait.
    [InlineData(5, 12, 10, 0, 0)] // The limit was lowered.
    [InlineData(4, 0, 1, 0, 4)]
    public void Combines_what_does_not_fit(int waiting, int sentLastHour, int limit, int alone, int combined) =>
        Assert.Equal((alone, combined), HourlyLimit.Divide(waiting, sentLastHour, limit));
}
