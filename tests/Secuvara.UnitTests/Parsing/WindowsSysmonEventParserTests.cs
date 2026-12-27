using Microsoft.Extensions.Time.Testing;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class WindowsSysmonEventParserTests
{
    private const string PowerShell = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
    private const string Lsass = @"C:\Windows\system32\lsass.exe";

    private readonly FakeTimeProvider _time = new();
    private readonly WindowsSysmonEventParser _parser;

    public WindowsSysmonEventParserTests() => _parser = new WindowsSysmonEventParser(_time);

    [Fact]
    public void A_command_line_below_the_web_server_is_reported()
    {
        var started = Start(
            @"C:\Windows\System32\cmd.exe", "cmd /c whoami", @"C:\Windows\System32\inetsrv\w3wp.exe", @"IIS APPPOOL\shop")!;

        Assert.Equal(("process.web-server-shell", @"IIS APPPOOL\shop"), (started.Type, started.User));
        Assert.Contains("cmd /c whoami", started.Excerpt, StringComparison.Ordinal);
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero), started.OccurredAtUtc);
    }

    [Fact]
    public void A_macro_that_starts_a_command_line_is_reported_whatever_the_command_is()
    {
        var started = Start(
            PowerShell, "powershell Get-Date", @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE")!;

        Assert.Equal(("process.suspicious-command", "powershell.exe"), (started.Type, started.Target));
        Assert.Contains("Pattern=WINWORD.EXE", started.Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void A_misused_program_is_reported_without_its_secrets()
    {
        var started = Start(
            @"C:\Windows\System32\certutil.exe", "certutil -decode a b --token hunter2", @"C:\Windows\explorer.exe")!;

        Assert.Equal("process.suspicious-command", started.Type);
        Assert.DoesNotContain("hunter2", started.Excerpt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\cmd.exe", "cmd /c dir", @"C:\Windows\explorer.exe")]
    [InlineData(@"C:\Program Files\Browser\browser.exe", "browser.exe", @"C:\Office\OUTLOOK.EXE")]
    public void Ordinary_programs_are_ignored(string program, string command, string parent) =>
        Assert.Null(Start(program, command, parent));

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:0:0:0:0:0:7", "2001:db8::7")]
    public void A_connection_to_the_internet_names_the_program_and_the_address(string written, string address)
    {
        var opened = Connect(written)!;

        Assert.Equal(("net.opened", address, @"C:\Temp\x.exe"), (opened.Type, opened.SourceIp, opened.Target));
        Assert.Contains("Port=tcp/443", opened.Excerpt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("192.168.1.10", "true")]
    [InlineData("127.0.0.1", "true")]
    [InlineData("fe80:0:0:0:0:0:0:1", "true")]
    [InlineData("203.0.113.7", "false")]
    [InlineData("-", "true")]
    public void Connections_inside_the_company_and_from_outside_are_ignored(string address, string isInitiated) =>
        Assert.Null(Connect(address, isInitiated));

    [Fact]
    public void The_same_connection_is_only_reported_again_after_a_while()
    {
        Assert.NotNull(Connect("203.0.113.7"));
        Assert.Null(Connect("203.0.113.7"));
        Assert.NotNull(Connect("203.0.113.8"));
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.NotNull(Connect("203.0.113.7"));
    }

    [Theory]
    [InlineData(@"C:\Temp\x.exe", "0x1010")]
    [InlineData(@"C:\Windows\System32\rundll32.exe", "0x1FFFFF")]
    [InlineData(@"C:\Temp\Windows\System32\svchost.exe", "0x1410")]
    [InlineData(@"E:\Windows\System32\svchost.exe", "0x1410")]
    public void A_program_that_can_read_the_passwords_in_memory_is_reported(string program, string access)
    {
        var opened = Open(program, access)!;

        Assert.Equal(("process.credentials-read", program, @"SHOP\anna"), (opened.Type, opened.Target, opened.User));
    }

    [Theory]
    [InlineData(@"C:\Temp\x.exe", "0x1000", Lsass)]
    [InlineData(@"C:\Temp\x.exe", "0x1fffff", @"C:\Windows\System32\notepad.exe")]
    [InlineData(@"C:\Temp\x.exe", "nonsense", Lsass)]
    [InlineData(@"C:\Windows\system32\svchost.exe", "0x1410", Lsass)]
    [InlineData(@"C:\ProgramData\Microsoft\Windows Defender\Platform\4.18\MsMpEng.exe", "0x1410", Lsass)]
    public void Harmless_access_is_ignored(string program, string access, string target) =>
        Assert.Null(Open(program, access, target));

    [Fact]
    public void Accounts_of_the_system_are_nobody() =>
        Assert.Null(Start(
            @"C:\Windows\System32\certutil.exe", "certutil -decode a b", "x", @"NT AUTHORITY\SYSTEM")!.User);

    [Fact]
    public void Other_records_are_ignored() => Assert.Null(_parser.Parse(Record(5, ("Image", "x"))));

    private CollectedEvent? Start(string program, string command, string parent, string user = @"SHOP\anna") =>
        _parser.Parse(Record(1, ("Image", program), ("CommandLine", command), ("User", user), ("ParentImage", parent)));

    private CollectedEvent? Connect(string address, string isInitiated = "true") => _parser.Parse(Record(
        3,
        ("Image", @"C:\Temp\x.exe"),
        ("User", @"SHOP\anna"),
        ("Protocol", "tcp"),
        ("Initiated", isInitiated),
        ("SourceIp", "192.168.1.5"),
        ("DestinationIp", address),
        ("DestinationPort", "443")));

    private CollectedEvent? Open(string program, string access, string target = Lsass) => _parser.Parse(Record(
        10,
        ("SourceImage", program),
        ("TargetImage", target),
        ("GrantedAccess", access),
        ("SourceUser", @"SHOP\anna"),
        ("TargetUser", @"NT AUTHORITY\SYSTEM")));

    // As Sysmon 15 writes it. The rule name is a dash when no rule has one.
    private static string Record(int id, params (string Name, string Value)[] data) => $"""
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <System>
            <Provider Name="Microsoft-Windows-Sysmon" Guid="5770385f-c22a-43e0-bf4c-06f5698ffbd9" />
            <EventID>{id}</EventID>
            <TimeCreated SystemTime="2026-12-27T10:00:00.0000000Z" />
            <EventRecordID>42</EventRecordID>
            <Channel>Microsoft-Windows-Sysmon/Operational</Channel>
            <Security UserID="S-1-5-18" />
          </System>
          <EventData>
            <Data Name="RuleName">-</Data>
            {string.Concat(data.Select(d => $"<Data Name=\"{d.Name}\">{d.Value}</Data>"))}
          </EventData>
        </Event>
        """;
}
