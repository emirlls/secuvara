using System.Runtime.CompilerServices;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Sources;

/// <summary>
/// A log that administrators can turn off. Without this check, a log that nobody writes would look
/// like a quiet day.
/// </summary>
/// <param name="source">The log.</param>
/// <param name="findState">Returns <see cref="SourceState.Working"/> or why there is nothing to read.</param>
/// <param name="timeProvider">Provides the time.</param>
internal sealed class SwitchedLogSource(ILogSource source, Func<SourceState> findState, TimeProvider timeProvider) : ILogSource
{
    public string Name => source.Name;

    public TimeSpan CheckInterval { get; init; } = TimeSpan.FromMinutes(1);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Check();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using var timer = timeProvider.CreateTimer(
            _ =>
            {
                if (!IsOn())
                {
                    stop.Cancel();
                }
            },
            state: null,
            CheckInterval,
            CheckInterval);
        await using var batches = source.ReadAsync(position, stop.Token).GetAsyncEnumerator(stop.Token);

        while (await MoveNextAsync(batches, cancellationToken))
        {
            yield return batches.Current;
        }
    }

    private async Task<bool> MoveNextAsync(IAsyncEnumerator<LogBatch> batches, CancellationToken cancellationToken)
    {
        try
        {
            return await batches.MoveNextAsync();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Check();
            throw new LogSourceException(SourceState.Failed, "The log was turned off for a moment.");
        }
    }

    // An exception in a timer would end the process. Reading again reports it properly.
    private bool IsOn()
    {
        try
        {
            return findState() == SourceState.Working;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Check()
    {
        if (findState() is var state and not SourceState.Working)
        {
            throw new LogSourceException(state, $"{Name} is not available.");
        }
    }
}
