using System.Runtime.CompilerServices;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Sources;

internal enum ProtectionState
{
    On,
    Off,

    /// <summary>It is not installed, or another antivirus protects the machine.</summary>
    NotInCharge,
}

/// <summary>
/// Checks whether the antivirus protection is on. The log only has the moment it was turned off, which
/// may be long before Secuvara was installed.
/// </summary>
internal sealed class ProtectionSource(
    string name, Func<ProtectionState> findState, TimeProvider timeProvider) : ILogSource
{
    public string Name => name;

    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(1);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var watch = new ProtectionWatch(position);

        while (true)
        {
            var state = findState();

            if (state == ProtectionState.NotInCharge)
            {
                throw new LogSourceException(
                    SourceState.NotConfigured, "Microsoft Defender does not protect this machine.");
            }

            var found = watch.Check(state == ProtectionState.On, timeProvider.GetUtcNow());
            yield return new LogBatch(found is null ? [] : [found], watch.Position);

            await Task.Delay(Interval, timeProvider, cancellationToken);
        }
    }
}
