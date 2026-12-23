using System.Runtime.CompilerServices;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;

namespace Secuvara.UnitTests.Parsing;

public sealed class SwitchedLogSourceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_log_that_nobody_writes_is_not_shown_as_working()
    {
        var source = new SwitchedLogSource(new Quiet(), () => SourceState.TurnedOff, TimeProvider.System);

        var exception = await Assert.ThrowsAsync<LogSourceException>(
            async () => await source.ReadAsync(null, Token).GetAsyncEnumerator(Token).MoveNextAsync());

        Assert.Equal(SourceState.TurnedOff, exception.State);
    }

    [Fact]
    public async Task Turning_a_log_off_later_is_noticed()
    {
        var state = SourceState.Working;
        var source = new SwitchedLogSource(new Quiet(), () => state, TimeProvider.System)
        {
            CheckInterval = TimeSpan.FromMilliseconds(20),
        };
        await using var batches = source.ReadAsync(null, Token).GetAsyncEnumerator(Token);
        Assert.True(await batches.MoveNextAsync());

        state = SourceState.TurnedOff;

        var exception = await Assert.ThrowsAsync<LogSourceException>(
            () => batches.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token));
        Assert.Equal(SourceState.TurnedOff, exception.State);
    }

    private sealed class Quiet : ILogSource
    {
        public string Name => "test/quiet";

        public async IAsyncEnumerable<LogBatch> ReadAsync(
            string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new LogBatch([], "1");
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }
}
