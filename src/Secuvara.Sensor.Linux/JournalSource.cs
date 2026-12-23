using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Linux;

/// <summary>Follows the login messages of OpenSSH in the systemd journal.</summary>
internal sealed class JournalSource : ILogSource
{
    // A full path, so that a manipulated PATH cannot make root run something else.
    private const string Journalctl = "/usr/bin/journalctl";

    private const int MaxBatchSize = 200;

    // Fields that start with an underscore are set by the journal itself. Matching the program and
    // user this way keeps ordinary users from inventing logins with "logger -t sshd".
    // OpenSSH 9.8 moved logins into a program of their own.
    private static readonly string[] s_matches =
        ["_UID=0", "_COMM=sshd", "+", "_UID=0", "_COMM=sshd-session"];

    public string Name => "journal/sshd";

    public async IAsyncEnumerable<LogBatch> ReadAsync(
        string? position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Without these rights journalctl works, but silently leaves out most of the messages.
        if (!Environment.IsPrivilegedProcess)
        {
            throw new LogSourceException(SourceState.PermissionDenied, "Reading the journal requires root.");
        }

        if (!File.Exists(Journalctl))
        {
            throw new LogSourceException(SourceState.NotFound, $"{Journalctl} does not exist.");
        }

        position ??= await FindEndAsync(cancellationToken);
        yield return new LogBatch([], position);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var process = Start(["--follow", "--lines=all", .. After(position), .. s_matches]);

        try
        {
            var lines = Channel.CreateBounded<string>(MaxBatchSize);
            var pump = PumpAsync(process.StandardOutput, lines.Writer, stop.Token);
            var errors = process.StandardError.ReadToEndAsync(stop.Token);

            while (await lines.Reader.WaitToReadAsync(cancellationToken))
            {
                List<CollectedEvent> events = [];

                for (var i = 0; i < MaxBatchSize && lines.Reader.TryRead(out var line); i++)
                {
                    var entry = JournalEntryParser.Parse(line);
                    position = entry.Cursor;

                    if (ToEvent(entry) is { } collected)
                    {
                        events.Add(collected);
                    }
                }

                yield return new LogBatch(events, position);
            }

            await pump;
            throw new LogSourceException(SourceState.Failed, $"journalctl stopped: {(await errors).Trim()}");
        }
        finally
        {
            await stop.CancelAsync();
            process.Kill();
        }
    }

    /// <summary>Returns an empty position when the journal is empty, which means "from the start".</summary>
    private static async Task<string> FindEndAsync(CancellationToken cancellationToken)
    {
        using var process = Start(["--lines=1"]);
        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(output) ? string.Empty : JournalEntryParser.Parse(output).Cursor;
    }

    private static string[] After(string position) => position.Length == 0 ? [] : [$"--after-cursor={position}"];

    private static Process Start(string[] arguments) =>
        Process.Start(new ProcessStartInfo(Journalctl, ["--output=json", "--quiet", "--no-pager", .. arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;

    private static async Task PumpAsync(
        StreamReader reader, ChannelWriter<string> writer, CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                await writer.WriteAsync(line, cancellationToken);
            }

            writer.Complete();
        }
        catch (Exception exception)
        {
            writer.Complete(exception);
        }
    }

    private static CollectedEvent? ToEvent(JournalEntry entry) =>
        SshdMessageParser.Parse(entry.Message) is { } attempt
            ? new CollectedEvent(
                attempt.Type, entry.TimeUtc, entry.Cursor, attempt.SourceIp, attempt.User, $"sshd: {entry.Message}")
            : null;
}
