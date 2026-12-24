using System.IO.Compression;
using Microsoft.Extensions.Logging.Abstractions;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.UnitTests.Parsing;

/// <summary>Reads real files while they grow and are rotated.</summary>
public sealed class LogFileSourceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("scv-").FullName;
    private int _next;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Log => Path.Combine(_directory, "access.log");

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Only_requests_from_now_on_are_read()
    {
        Write(Log, 3);
        await using var reader = await OpenAsync();

        Write(Log, 2);

        Assert.Equal([3, 4], await reader.ReadAsync(2));
    }

    [Fact]
    public async Task Continues_where_it_stopped()
    {
        Write(Log, 3);
        string position;
        await using (var reader = await OpenAsync())
        {
            Write(Log, 2);
            await reader.ReadAsync(2);
            position = reader.Position;
        }

        Write(Log, 2);
        await using var next = await OpenAsync(position);

        Assert.Equal([5, 6], await next.ReadAsync(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_lost_when_the_file_is_renamed(bool isRunning)
    {
        Write(Log, 3);
        await CheckRotationAsync(isRunning, () =>
        {
            Write(Log, 2);
            File.Move(Log, Log + ".1");
            Write(Log + ".1", 1); // The web server keeps writing until it reopens its log.
            Write(Log, 2);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_lost_when_the_file_is_copied_and_emptied(bool isRunning)
    {
        Write(Log, 3);
        await CheckRotationAsync(isRunning, () =>
        {
            Write(Log, 3);
            File.Copy(Log, Log + ".1");
            File.WriteAllText(Log, string.Empty);
            Write(Log, 2);
        });
    }

    [Fact]
    public async Task Nothing_is_lost_when_the_file_is_rotated_twice_while_the_sensor_is_stopped()
    {
        Write(Log, 3);
        await CheckRotationAsync(isRunning: false, () =>
        {
            Write(Log, 1);
            File.Move(Log, Log + ".1");
            Write(Log, 2);
            File.Move(Log + ".1", Log + ".2");
            File.Move(Log, Log + ".1");
            Write(Log, 2);
        });
    }

    [Fact]
    public async Task Nothing_is_lost_when_files_are_compressed_while_the_sensor_is_stopped()
    {
        Write(Log, 3);
        await CheckRotationAsync(isRunning: false, () =>
        {
            Write(Log, 2000); // Continues in the middle of the file.
            Compress(Log, Log + ".3.gz");
            Write(Log, 2); // Came and went without ever being seen.
            Compress(Log, Log + ".2.gz");
            Write(Log, 2);
            File.Move(Log, Log + ".1");
            Write(Log, 2);
        });
    }

    [Fact]
    public async Task Compressed_files_that_were_read_before_are_not_read_again()
    {
        Write(Log, 3);
        string position;
        await using (var reader = await OpenAsync())
        {
            Write(Log, 2);
            await reader.ReadAsync(2);
            Compress(Log, Log + ".1.gz");
            Write(Log, 1);
            await reader.ReadAsync(1);
            position = reader.Position;
        }

        await using var next = await OpenAsync(position);
        Write(Log, 1);

        Assert.Equal([6], await next.ReadAsync(1));
        Assert.Empty(await next.ReadUntilQuietAsync());
    }

    [Fact]
    public async Task A_compressed_file_is_continued_after_another_interruption()
    {
        Write(Log, 1);
        string position;
        await using (var reader = await OpenAsync())
        {
            position = reader.Position;
        }

        Write(Log, 3000);
        Compress(Log, Log + ".1.gz");
        Write(Log, 1);
        List<int> read = [];

        // A batch has at most 1000 lines, so every round stops in the middle.
        while (read.Count < 3001)
        {
            await using var reader = await OpenAsync(position);
            read.AddRange(await reader.ReadBatchAsync());
            position = reader.Position;
        }

        Assert.Equal(Enumerable.Range(1, 3001), read);
    }

    // The clock of Windows Server only moves on every few milliseconds.
    [Fact]
    public async Task Files_with_the_same_time_are_read_in_the_order_in_which_they_were_written()
    {
        Write(Log, 1);
        string position;
        await using (var reader = await OpenAsync())
        {
            position = reader.Position;
        }

        Write(Log, 3);
        Compress(Log, Log + ".1.gz");
        Write(Log, 1);
        File.SetLastWriteTimeUtc(Log, File.GetLastWriteTimeUtc(Log + ".1.gz"));
        await using var next = await OpenAsync(position);

        Assert.Equal([1, 2, 3, 4], await next.ReadAsync(4));
    }

    [Fact]
    public async Task Old_compressed_files_are_not_read_when_the_log_is_new()
    {
        Write(Log, 3);
        Compress(Log, Log + ".1.gz");
        Write(Log, 1);

        await using var reader = await OpenAsync();
        Write(Log, 1);

        Assert.Equal([4], await reader.ReadAsync(1));
        Assert.Empty(await reader.ReadUntilQuietAsync());
    }

    [Fact]
    public async Task A_damaged_compressed_file_does_not_stop_the_log()
    {
        Write(Log, 1);
        await using var reader = await OpenAsync();

        File.WriteAllText(Log + ".2.gz", "This is not compressed at all.");
        Write(Log + ".tmp", 500);
        Compress(Log + ".tmp", Log + ".1.gz");
        File.WriteAllBytes(Log + ".1.gz", File.ReadAllBytes(Log + ".1.gz")[..200]);
        _next = 900;
        Write(Log, 1);

        Assert.Contains(900, await reader.ReadUntilQuietAsync());
    }

    [Fact]
    public async Task A_copy_of_the_log_is_not_read_again()
    {
        Write(Log, 5);
        await using var reader = await OpenAsync();
        File.Copy(Log, Log + ".backup");

        Write(Log, 1);

        Assert.Equal([5], await reader.ReadAsync(1));
        Assert.Empty(await reader.ReadUntilQuietAsync());
    }

    [Fact]
    public async Task An_idle_file_does_not_replay_its_past()
    {
        Write(Log, 5);
        File.SetLastWriteTimeUtc(Log, DateTime.UtcNow.AddDays(-30));
        await using var reader = await OpenAsync();

        Write(Log, 1);

        Assert.Equal([5], await reader.ReadAsync(1));
    }

    [Fact]
    public async Task Half_a_line_waits_for_the_rest()
    {
        Write(Log, 1);
        await using var reader = await OpenAsync();
        var line = Line(1);

        File.AppendAllText(Log, line[..40]);
        Assert.Empty(await reader.ReadUntilQuietAsync());
        File.AppendAllText(Log, line[40..] + "\n");

        Assert.Equal([1], await reader.ReadAsync(1));
    }

    [Fact]
    public async Task Skips_the_space_that_iis_reserves_at_the_end()
    {
        Write(Log, 1);
        await using var reader = await OpenAsync();
        var end = new FileInfo(Log).Length;

        File.AppendAllText(Log, new string('\0', 5000));
        Assert.Empty(await reader.ReadUntilQuietAsync());
        await using (var stream = new FileStream(Log, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            stream.Position = end;
            stream.Write(System.Text.Encoding.UTF8.GetBytes(Line(1) + "\n"));
        }

        Assert.Equal([1], await reader.ReadAsync(1));
    }

    [Fact]
    public async Task An_endless_line_does_not_stop_the_log()
    {
        Write(Log, 1);
        await using var reader = await OpenAsync();

        File.AppendAllText(Log, new string('x', 1_000_000) + "\n");
        _next = 7;
        Write(Log, 1);

        Assert.Equal([7], await reader.ReadAsync(1));
    }

    [Fact]
    public async Task Iis_fields_are_known_after_a_restart()
    {
        var iis = Path.Combine(_directory, "u_ex261223.log");
        File.WriteAllText(iis, "#Software: IIS\n#Fields: date time c-ip cs-method cs-uri-stem sc-status\n");
        File.AppendAllText(iis, "2026-12-23 11:00:05 203.0.113.7 GET /0 200\n");
        string position;
        await using (var reader = await OpenAsync(null, "u_ex*.log", () => new IisLogParser()))
        {
            File.AppendAllText(iis, "#Fields: date time cs-method cs-uri-stem c-ip sc-status\n2026-12-23 11:00:05 GET /1 203.0.113.7 200\n");
            Assert.Equal([1], await reader.ReadAsync(1));
            position = reader.Position;
        }

        File.AppendAllText(iis, "2026-12-23 11:00:05 GET /2 203.0.113.7 200\n");
        await using var next = await OpenAsync(position, "u_ex*.log", () => new IisLogParser());

        Assert.Equal([2], await next.ReadAsync(1));
    }

    [Fact]
    public async Task A_machine_without_a_web_server_is_not_a_problem() =>
        Assert.Equal(SourceState.NotConfigured, (await Assert.ThrowsAsync<LogSourceException>(() => OpenAsync())).State);

    [Fact]
    public async Task A_log_that_disappeared_is_a_problem()
    {
        Write(Log, 1);
        string position;
        await using (var reader = await OpenAsync())
        {
            position = reader.Position;
        }

        File.Delete(Log);

        Assert.Equal(SourceState.NotFound, (await Assert.ThrowsAsync<LogSourceException>(() => OpenAsync(position))).State);
    }

    // Web servers such as IIS only create their log with the first requests.
    [Fact]
    public async Task A_log_that_appears_later_is_read_from_its_start()
    {
        var source = Create("*access*.log", () => new CombinedLogParser());
        await Assert.ThrowsAsync<LogSourceException>(() => Reader.OpenAsync(source, position: null));

        Write(Log, 2);
        await using var reader = await Reader.OpenAsync(source, position: null);

        Assert.Equal([0, 1], await reader.ReadAsync(2));
    }

    [Fact]
    public async Task An_unknown_format_is_a_problem()
    {
        File.WriteAllLines(Log, Enumerable.Range(0, 10).Select(i => $"{{\"path\":\"/{i}\"}}"));

        Assert.Equal(SourceState.Failed, (await Assert.ThrowsAsync<LogSourceException>(() => OpenAsync())).State);
    }

    // The server refuses more than 1000 events at once, and the sensor would be stuck.
    [Fact]
    public async Task Lines_that_stand_for_many_events_are_sent_in_parts()
    {
        var log = Path.Combine(_directory, "auth.log");
        File.WriteAllText(log, "2026-01-01T12:00:00Z web-1 cron[1]: start\n");
        var source = new LogFileSource(
            "syslog/test", [log], () => new AuthLogParser(TimeProvider.System), TimeProvider.System, NullLogger<LogFileSource>.Instance)
        { PollInterval = TimeSpan.FromMilliseconds(20) };
        await using var batches = source.ReadAsync(null, Token).GetAsyncEnumerator(Token);
        Assert.True(await batches.MoveNextAsync());
        var start = batches.Current.Position;
        File.AppendAllLines(log, Enumerable.Repeat(
            "2026-01-01T12:00:00Z web-1 sshd[1]: message repeated 100 times: [ Failed password for root from 203.0.113.7 port 1 ssh2]", 25));

        List<LogBatch> read = [];
        while (read.Sum(batch => batch.Events.Count) < 2500)
        {
            Assert.True(await batches.MoveNextAsync());
            read.Add(batches.Current);
        }

        Assert.All(read, batch => Assert.InRange(batch.Events.Count, 1, 1000));
        Assert.Equal(2500, read.SelectMany(batch => batch.Events).Select(e => e.SourceRef).Distinct().Count());
        Assert.Equal(start, read[0].Position);
        Assert.NotEqual(start, read[^1].Position);
    }

    private async Task CheckRotationAsync(bool isRunning, Action rotate)
    {
        var first = _next;
        var reader = await OpenAsync();

        if (!isRunning)
        {
            var position = reader.Position;
            await reader.DisposeAsync();
            rotate();
            reader = await OpenAsync(position);
        }
        else
        {
            rotate();
        }

        await using (reader)
        {
            var read = await reader.ReadAsync(_next - first);
            Assert.Equal(Enumerable.Range(first, _next - first), read.Order());
            Assert.Empty(await reader.ReadUntilQuietAsync());
        }
    }

    private void Write(string path, int count)
    {
        File.AppendAllLines(path, Enumerable.Range(_next, count).Select(Line));
        _next += count;
    }

    // Like gzip, which keeps the time of the original.
    private static void Compress(string path, string target)
    {
        using (var source = File.OpenRead(path))
        using (var stream = new GZipStream(File.Create(target), CompressionLevel.Fastest))
        {
            source.CopyTo(stream);
        }

        File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(path));
        File.Delete(path);
    }

    private static string Line(int number) =>
        $"203.0.113.7 - - [23/Dec/2026:14:00:05 +0000] \"GET /{number} HTTP/1.1\" 200 1 \"-\" \"curl\"";

    private Task<Reader> OpenAsync(string? position = null) =>
        OpenAsync(position, "*access*.log", () => new CombinedLogParser());

    private Task<Reader> OpenAsync(string? position, string pattern, Func<ILogLineParser> createParser) =>
        Reader.OpenAsync(Create(pattern, createParser), position);

    private LogFileSource Create(string pattern, Func<ILogLineParser> createParser) => new(
        "web/test", [Path.Combine(_directory, pattern)], createParser, TimeProvider.System, NullLogger<LogFileSource>.Instance)
    {
        PollInterval = TimeSpan.FromMilliseconds(20),
    };

    private sealed class Reader(IAsyncEnumerator<LogBatch> batches, CancellationTokenSource stop) : IAsyncDisposable
    {
        private readonly Queue<int> _read = [];
        private Task<bool>? _pending;

        public string Position => batches.Current.Position;

        public static async Task<Reader> OpenAsync(LogFileSource source, string? position)
        {
            var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var batches = source.ReadAsync(position, stop.Token).GetAsyncEnumerator(stop.Token);
            Assert.True(await batches.MoveNextAsync());
            return new Reader(batches, stop);
        }

        public async Task<IReadOnlyList<int>> ReadAsync(int count)
        {
            while (_read.Count < count)
            {
                Assert.True(await MoveAsync(TimeSpan.FromSeconds(20)), $"Only {_read.Count} of {count} requests were read.");
            }

            return [.. Enumerable.Range(0, count).Select(_ => _read.Dequeue())];
        }

        public async Task<IReadOnlyList<int>> ReadBatchAsync()
        {
            Assert.True(await MoveAsync(TimeSpan.FromSeconds(20)), "Nothing was read.");
            return [.. _read];
        }

        public async Task<IReadOnlyList<int>> ReadUntilQuietAsync()
        {
            while (await MoveAsync(TimeSpan.FromMilliseconds(300)))
            {
            }

            return [.. _read];
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();

            if (_pending is not null)
            {
                await _pending.ContinueWith(_ => { }, TaskScheduler.Default);
            }

            await batches.DisposeAsync();
            stop.Dispose();
        }

        private async Task<bool> MoveAsync(TimeSpan timeout)
        {
            _pending ??= batches.MoveNextAsync().AsTask();

            if (await Task.WhenAny(_pending, Task.Delay(timeout, Token)) != _pending)
            {
                return false;
            }

            await _pending;
            _pending = null;

            foreach (var collected in batches.Current.Events)
            {
                _read.Enqueue(int.Parse(collected.Web!.Target.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture));
            }

            return true;
        }
    }
}
