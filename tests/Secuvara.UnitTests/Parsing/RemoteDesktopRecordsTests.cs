using System.Globalization;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class RemoteDesktopRecordsTests
{
    private const string Attacker = "203.0.113.7";

    private static readonly DateTimeOffset s_time = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_refusal_tells_the_address() =>
        Assert.Equal(Attacker, Find(Refused(0.2, Attacker), Refused(0.4, Attacker), Connected(-1, "198.51.100.9:50000")));

    [Theory]
    [InlineData("203.0.113.7:50000", Attacker)]
    [InlineData("[2001:db8::7]:50000", "2001:db8::7")]
    public void Without_a_refusal_the_connection_before_it_does(string client, string address) =>
        Assert.Equal(address, Find(Connected(-1, client)));

    [Fact]
    public void Nobody_is_accused_when_it_could_be_two()
    {
        Assert.Null(Find(Refused(0.2, Attacker), Refused(0.4, "198.51.100.9")));
        Assert.Null(Find(Connected(-1, $"{Attacker}:50000"), Connected(-2, "198.51.100.9:50000")));
        Assert.Null(Find(Refused(0.2, Attacker), Refused(0.4, "nonsense")));
    }

    [Fact]
    public void Records_from_another_time_do_not_count() =>
        Assert.Null(Find(Refused(-6, Attacker), Refused(3, Attacker), Connected(1, $"{Attacker}:50000")));

    [Fact]
    public void A_broken_record_is_skipped()
    {
        Assert.Null(Find());
        Assert.Equal(Attacker, Find("nonsense", "<Event/>", Refused(0.2, Attacker)));
    }

    private static string? Find(params string[] records) => RemoteDesktopRecords.FindAddress(records, s_time);

    private static string Refused(double seconds, string address) => Record(140, seconds, "IPString", address);

    private static string Connected(double seconds, string address) => Record(131, seconds, "ClientIP", address);

    private static string Record(int id, double seconds, string field, string value) => $"""
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <System>
            <EventID>{id}</EventID>
            <TimeCreated SystemTime="{s_time.AddSeconds(seconds).ToString("O", CultureInfo.InvariantCulture)}" />
            <EventRecordID>1</EventRecordID>
          </System>
          <EventData><Data Name="{field}">{value}</Data></EventData>
        </Event>
        """;
}
