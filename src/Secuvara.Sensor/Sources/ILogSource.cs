using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>
/// A log of the operating system. The log itself is the buffer: as long as the server has not
/// confirmed a position, reading starts there again.
/// </summary>
public interface ILogSource
{
    string Name { get; }

    /// <summary>
    /// Reads until cancelled. The first batch is returned as soon as the log could be opened, even
    /// when it is empty. Without a position, only records written from now on are returned.
    /// </summary>
    /// <exception cref="LogSourceException">The log cannot be read.</exception>
    IAsyncEnumerable<LogBatch> ReadAsync(string? position, CancellationToken cancellationToken);
}

/// <param name="Position">Where to continue after this batch.</param>
public sealed record LogBatch(IReadOnlyList<CollectedEvent> Events, string Position);

public sealed class LogSourceException(SourceState state, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public SourceState State { get; } = state;
}
