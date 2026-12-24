using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Detection;

namespace Secuvara.UnitTests.Detection;

public sealed class EventBudgetTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly EventBudget _budget;

    public EventBudgetTests() => _budget = new EventBudget(_time);

    [Fact]
    public void A_sensor_cannot_send_without_end()
    {
        Assert.True(_budget.TrySpend(1, EventBudget.Burst));
        Assert.False(_budget.TrySpend(1, 1));

        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.False(_budget.TrySpend(1, (10 * EventBudget.PerSecond) + 1));
        Assert.True(_budget.TrySpend(1, 10 * EventBudget.PerSecond));
    }

    [Fact]
    public void Sensors_do_not_share_a_budget()
    {
        Assert.True(_budget.TrySpend(1, EventBudget.Burst));

        Assert.True(_budget.TrySpend(2, 1));
    }

    [Fact]
    public void Waiting_does_not_save_up_more_than_the_burst()
    {
        Assert.True(_budget.TrySpend(1, 1));
        _time.Advance(TimeSpan.FromDays(30));

        Assert.False(_budget.TrySpend(1, EventBudget.Burst + 1));
    }

    [Fact]
    public void The_machine_of_the_server_has_no_limit()
    {
        Assert.True(_budget.TrySpend(0, EventBudget.Burst));
        Assert.True(_budget.TrySpend(0, EventBudget.Burst));
    }
}
