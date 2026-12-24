using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class WindowsDefenderEventParserTests
{
    [Fact]
    public void A_detected_threat_is_found()
    {
        var threat = WindowsDefenderEventParser.Parse("""
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <EventID>1116</EventID>
                <TimeCreated SystemTime="2026-12-24T19:40:00.0000000Z" />
                <EventRecordID>42</EventRecordID>
              </System>
              <EventData>
                <Data Name="Threat Name">Trojan:Win32/Meterpreter</Data>
                <Data Name="Path">file:_C:\Users\user\payload.exe</Data>
                <Data Name="Process Name">C:\Windows\explorer.exe</Data>
              </EventData>
            </Event>
            """)!;

        Assert.Equal(CollectedEventTypes.ThreatFound, threat.Type);
        Assert.Equal("Trojan:Win32/Meterpreter", threat.Target);
        Assert.Contains("payload.exe", threat.Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void Turning_off_the_protection_is_found()
    {
        var disabled = WindowsDefenderEventParser.Parse("""
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <EventID>5001</EventID>
                <TimeCreated SystemTime="2026-12-24T19:41:00.0000000Z" />
                <EventRecordID>43</EventRecordID>
              </System>
            </Event>
            """)!;

        Assert.Equal(CollectedEventTypes.ProtectionDisabled, disabled.Type);
    }

    [Theory]
    [InlineData(5000)]
    [InlineData(1150)]
    public void Other_records_are_ignored(int eventId) =>
        Assert.Null(WindowsDefenderEventParser.Parse($"""
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <EventID>{eventId}</EventID>
                <TimeCreated SystemTime="2026-12-24T19:42:00.0000000Z" />
                <EventRecordID>44</EventRecordID>
              </System>
            </Event>
            """));
}
