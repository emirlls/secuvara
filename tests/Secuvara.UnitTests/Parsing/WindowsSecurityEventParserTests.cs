using Secuvara.Domain.Events;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class WindowsSecurityEventParserTests
{
    [Fact]
    public void Reads_a_failed_remote_login()
    {
        var collected = WindowsSecurityEventParser.Parse(Logon(4625, "admin", "10", "203.0.113.7"))!;

        Assert.Equal(EventTypes.AuthenticationFailure, collected.Type);
        Assert.Equal("admin", collected.User);
        Assert.Equal("203.0.113.7", collected.SourceIp);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero), collected.OccurredAtUtc);
        Assert.StartsWith("Security#4711@", collected.SourceRef, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-")]
    [InlineData("")]
    public void A_failed_login_may_have_no_address(string ip) =>
        Assert.Null(WindowsSecurityEventParser.Parse(Logon(4625, "admin", "3", ip))!.SourceIp);

    [Theory]
    [InlineData("3")]
    [InlineData("10")]
    public void The_remote_desktop_service_may_know_a_missing_address(string logonType)
    {
        var collected = WindowsSecurityEventParser.Parse(
            Logon(4625, "admin", logonType, "-"),
            findRemoteDesktopAddress: time => time.Hour == 12 ? "203.0.113.7" : null)!;

        Assert.Equal("203.0.113.7", collected.SourceIp);
        Assert.EndsWith("IpFrom=RdpCoreTS", collected.Excerpt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4625, "3", "198.51.100.9")]
    [InlineData(4625, "8", "-")]
    [InlineData(4624, "3", "-")]
    public void The_remote_desktop_service_is_only_asked_when_it_can_help(int id, string logonType, string ip) =>
        WindowsSecurityEventParser.Parse(
            Logon(id, "admin", logonType, ip),
            findRemoteDesktopAddress: _ => throw new InvalidOperationException("Not needed"));

    [Fact]
    public void Reads_a_successful_remote_login() =>
        Assert.Equal(
            EventTypes.AuthenticationSuccess,
            WindowsSecurityEventParser.Parse(Logon(4624, "admin", "3", "203.0.113.7"))!.Type);

    // Only failed logons have a status.
    [Fact]
    public void The_excerpt_leaves_out_a_missing_status()
    {
        var xml = Logon(4624, "admin", "3", "203.0.113.7")
            .Replace("<Data Name=\"Status\">0xc000006d</Data>", string.Empty, StringComparison.Ordinal);

        Assert.Equal(
            "EventID=4624 User=admin Ip=203.0.113.7 LogonType=3", WindowsSecurityEventParser.Parse(xml)!.Excerpt);
    }

    [Theory]
    [InlineData(4624, "admin", "3", "-")]
    [InlineData(4624, "SERVER1$", "3", "203.0.113.7")]
    [InlineData(4624, "ANONYMOUS LOGON", "3", "203.0.113.7")]
    [InlineData(4624, "admin", "2", "127.0.0.1")]
    [InlineData(4625, "admin", "2", "127.0.0.1")]
    [InlineData(4625, "service", "5", "-")]
    [InlineData(4688, "admin", "3", "203.0.113.7")]
    public void Ignores_logins_that_say_nothing_about_remote_access(int id, string user, string type, string ip) =>
        Assert.Null(WindowsSecurityEventParser.Parse(Logon(id, user, type, ip)));

    // The account name is chosen by whoever tries to log in and must not stop the sensor.
    [Fact]
    public void Survives_control_characters_in_an_account_name() =>
        Assert.Equal("a\u0001b", WindowsSecurityEventParser.Parse(Logon(4625, "a&#x1;b", "3", "203.0.113.7"))!.User);

    [Fact]
    public void Reads_who_cleared_the_log()
    {
        var collected = WindowsSecurityEventParser.Parse("""
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System>
                <Provider Name="Microsoft-Windows-Eventlog" />
                <EventID>1102</EventID>
                <TimeCreated SystemTime="2026-01-01T12:00:00.0000000Z" />
                <EventRecordID>1</EventRecordID>
              </System>
              <UserData>
                <LogFileCleared xmlns="http://manifests.microsoft.com/win/2004/08/windows/eventlog">
                  <SubjectUserName>mallory</SubjectUserName>
                </LogFileCleared>
              </UserData>
            </Event>
            """)!;

        Assert.Equal(EventTypes.LogCleared, collected.Type);
        Assert.Equal("mallory", collected.User);
    }

    private static string Logon(int id, string user, string logonType, string ip) => $"""
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <System>
            <Provider Name="Microsoft-Windows-Security-Auditing" />
            <EventID>{id}</EventID>
            <TimeCreated SystemTime="2026-01-01T12:00:00.0000000Z" />
            <EventRecordID>4711</EventRecordID>
            <Computer>server-1</Computer>
          </System>
          <EventData>
            <Data Name="TargetUserName">{user}</Data>
            <Data Name="Status">0xc000006d</Data>
            <Data Name="LogonType">{logonType}</Data>
            <Data Name="IpAddress">{ip}</Data>
          </EventData>
        </Event>
        """;
}
