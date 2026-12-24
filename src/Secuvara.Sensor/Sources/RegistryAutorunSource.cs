using System.Runtime.CompilerServices;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>One program that an autorun location starts.</summary>
/// <param name="Location">A readable place, such as HKCU\...\Run.</param>
/// <param name="Name">The name of the entry.</param>
/// <param name="Command">What it starts.</param>
/// <param name="Owner">The account it runs for, or null for the machine.</param>
internal sealed record AutorunEntry(string Location, string Name, string Command, string? Owner);

/// <summary>
/// Reports programs that were added to an autorun location, such as a registry Run key. Its position
/// is the set of entries it has already seen, so that it stays quiet about the ones from before a
/// restart.
/// </summary>
internal sealed class RegistryAutorunSource(
    string name, Func<IReadOnlyList<AutorunEntry>> read, TimeProvider timeProvider) : ILogSource
{
    // An autorun location holds a handful of entries. The cap only guards against a runaway position.
    private const int MaxRemembered = 2_000;
    private const char Separator = '\n';

    public string Name => name;

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        HashSet<string> known;
        if (position is null)
        {
            // What is already there is normal. Only later additions are worth telling.
            known = [.. read().Select(Id)];
            yield return new LogBatch([], ToPosition(known));
        }
        else
        {
            known = [.. position.Split(Separator, StringSplitOptions.RemoveEmptyEntries)];
            yield return new LogBatch([], position);
        }

        while (true)
        {
            await Task.Delay(Interval, timeProvider, cancellationToken);

            var added = read().Where(entry => known.Add(Id(entry))).ToList();
            if (added.Count == 0)
            {
                continue;
            }

            if (known.Count > MaxRemembered)
            {
                known = [.. read().Select(Id)];
            }

            yield return new LogBatch([.. added.Select(ToEvent)], ToPosition(known));
        }
    }

    private CollectedEvent ToEvent(AutorunEntry entry) => new(
        CollectedEventTypes.AutorunAdded,
        timeProvider.GetUtcNow(),
        Id(entry),
        SourceIp: null,
        entry.Owner,
        $@"{entry.Location}\{entry.Name}: {CommandText.Mask(entry.Command)}")
    {
        Target = entry.Name,
    };

    private static string Id(AutorunEntry entry) => $@"{entry.Location}\{entry.Name}".ToLowerInvariant();

    private static string ToPosition(IEnumerable<string> known) => string.Join(Separator, known);
}
