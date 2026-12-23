using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class JournalEntryParserTests
{
    [Fact]
    public void Reads_the_cursor_time_and_message()
    {
        var entry = JournalEntryParser.Parse(
            """{"__CURSOR":"s=1;i=2","__REALTIME_TIMESTAMP":"1767268800123456","MESSAGE":"hello"}""");

        Assert.Equal("s=1;i=2", entry.Cursor);
        Assert.Equal("hello", entry.Message);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero).AddMicroseconds(123456), entry.TimeUtc);
    }

    // journalctl writes messages with unprintable characters as a list of bytes.
    [Fact]
    public void Reads_a_message_written_as_bytes() =>
        Assert.Equal("hi\u001b", JournalEntryParser.Parse(
            """{"__CURSOR":"c","__REALTIME_TIMESTAMP":"1","MESSAGE":[104,105,27]}""").Message);

    [Theory]
    [InlineData("""{"__CURSOR":"c","__REALTIME_TIMESTAMP":"1"}""")]
    [InlineData("""{"__CURSOR":"c","__REALTIME_TIMESTAMP":"1","MESSAGE":null}""")]
    public void Treats_a_missing_message_as_empty(string json) =>
        Assert.Empty(JournalEntryParser.Parse(json).Message);

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"MESSAGE":"no cursor"}""")]
    public void Refuses_what_it_does_not_understand(string line) =>
        Assert.Throws<FormatException>(() => JournalEntryParser.Parse(line));
}
