using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;

namespace Secuvara.UnitTests.Sensors;

public sealed class SourceStatusBoardTests
{
    [Fact]
    public void Every_source_is_listed_once_with_its_last_state()
    {
        var board = new SourceStatusBoard();
        Assert.True(board.Set("b", SourceState.NotFound));
        Assert.True(board.Set("a", SourceState.Working));
        Assert.True(board.Set("b", SourceState.Working));
        Assert.False(board.Set("b", SourceState.Working));

        Assert.Equal(["a", "b"], board.GetAll().Select(source => source.Name));
        Assert.All(board.GetAll(), source => Assert.Equal(SourceState.Working, source.State));
    }

    /// <summary>All sources report for the first time while the sensor sends its first heartbeat.</summary>
    [Fact]
    public async Task Sources_may_report_while_the_list_is_read()
    {
        for (var round = 0; round < 200; round++)
        {
            var board = new SourceStatusBoard();
            var reports = Task.Run(
                () =>
                {
                    for (var i = 0; i < 500; i++)
                    {
                        board.Set($"source{i}", SourceState.Working);
                    }
                },
                TestContext.Current.CancellationToken);

            while (!reports.IsCompleted)
            {
                _ = board.GetAll().ToList();
            }

            await reports;
            Assert.Equal(500, board.GetAll().Count());
        }
    }
}
