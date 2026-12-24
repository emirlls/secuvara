using Secuvara.Application.Users;

namespace Secuvara.UnitTests;

public sealed class SignInDelayTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(8, 8)]
    [InlineData(9, 15)]
    [InlineData(int.MaxValue, 15)]
    public void Every_further_failure_costs_more_time_up_to_a_limit(int failures, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), SignInDelay.After(failures));
}
