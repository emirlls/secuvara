using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.UnitTests.Parsing;

/// <summary>Watches real files while lines are added to them.</summary>
public sealed class NewLineSourceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("scv-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string FilePath => Path.Combine(_root, "keys");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Only_lines_that_are_added_from_now_on_are_reported()
    {
        Write("old");
        await using var batches = Read(null);
        Assert.Empty((await NextAsync(batches)).Events);

        Write("# comment", "old", "new --password hunter2");

        var added = Assert.Single((await NextAsync(batches)).Events);
        Assert.Equal("account.ssh-key-added", added.Type);
        Assert.Equal($"{FilePath}: new --password ***", added.Excerpt);
        Assert.Equal("anna", added.User);
        Assert.Equal(FilePath, added.File);
    }

    [Fact]
    public async Task Every_line_of_a_new_file_is_reported()
    {
        await using var batches = Read(null);
        Assert.Empty((await NextAsync(batches)).Events);

        Write("a", "b");

        Assert.Equal(2, (await NextAsync(batches)).Events.Count);
    }

    [Fact]
    public async Task Lines_that_were_added_while_the_sensor_was_stopped_are_reported()
    {
        Write("old");
        var position = await FirstPositionAsync();
        Write("old", "new");

        // The server recognizes the reference when the position could not be saved in between.
        List<CollectedEvent> added = [];
        for (var i = 0; i < 2; i++)
        {
            await using var batches = Read(position);
            Assert.Empty((await NextAsync(batches)).Events);
            added.Add(Assert.Single((await NextAsync(batches)).Events));
        }

        Assert.All(added, e => Assert.EndsWith(": new", e.Excerpt, StringComparison.Ordinal));
        Assert.Single(added.Select(e => e.SourceRef).Distinct());
    }

    [Fact]
    public async Task An_empty_file_is_remembered_as_empty()
    {
        var position = await FirstPositionAsync();
        Assert.Equal(string.Empty, position);
        Write("new");

        await using var batches = Read(position);
        Assert.Empty((await NextAsync(batches)).Events);
        Assert.Single((await NextAsync(batches)).Events);
    }

    [Fact]
    public async Task A_line_that_was_removed_is_new_when_it_comes_back()
    {
        Write("a", "b");
        await using var batches = Read(null);
        var both = (await NextAsync(batches)).Position;

        Write("a");
        var one = await NextAsync(batches);
        Assert.Empty(one.Events);
        Assert.True(one.Position.Length < both.Length);

        Write("a", "b");
        Assert.EndsWith(": b", Assert.Single((await NextAsync(batches)).Events).Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_position_never_becomes_longer_than_the_server_allows()
    {
        Write([.. Enumerable.Range(0, 2_000).Select(i => $"line{i}")]);
        Assert.InRange((await FirstPositionAsync()).Length, 1, 20_000);

        Write([.. Enumerable.Range(0, 2_001).Select(i => $"line{i}")]);
        var position = await FirstPositionAsync();
        Assert.InRange(position.Length, 1, 20_000);

        // Nothing can be compared with it, so that everything counts as known.
        await using var batches = Read(position);
        Assert.Empty((await NextAsync(batches)).Events);
        Write("new");
        Assert.Single((await NextAsync(batches)).Events);
    }

    [Fact]
    public async Task Many_lines_are_sent_in_parts_that_the_server_accepts()
    {
        await using var batches = Read(null);
        var first = (await NextAsync(batches)).Position;
        Write([.. Enumerable.Range(0, 450).Select(i => $"line{i}")]);

        LogBatch[] parts = [await NextAsync(batches), await NextAsync(batches), await NextAsync(batches)];

        Assert.Equal([200, 200, 50], parts.Select(part => part.Events.Count));
        Assert.Equal([first, first], parts[..2].Select(part => part.Position));
        Assert.NotEqual(first, parts[2].Position);
    }

    private async Task<string> FirstPositionAsync()
    {
        await using var batches = Read(null);
        return (await NextAsync(batches)).Position;
    }

    private IAsyncEnumerator<LogBatch> Read(string? position) =>
        new NewLineSource(
            "files/test",
            [new LineWatch("account.ssh-key-added", () => [FilePath], BackdoorText.OfScript)],
            new Facts(),
            TimeProvider.System)
        {
            Interval = TimeSpan.FromMilliseconds(50),
        }.ReadAsync(position, Token).GetAsyncEnumerator(Token);

    private static async Task<LogBatch> NextAsync(IAsyncEnumerator<LogBatch> batches)
    {
        Assert.True(await batches.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token));
        return batches.Current;
    }

    // Replaced at once, so that no half written file is read.
    private void Write(params string[] lines)
    {
        var copy = FilePath + ".new";
        File.WriteAllLines(copy, lines);
        File.Move(copy, FilePath, overwrite: true);
    }

    private sealed class Facts : IFileFacts
    {
        public FileFacts Read(string path) => new(DateTimeOffset.UtcNow, "anna");
    }
}
