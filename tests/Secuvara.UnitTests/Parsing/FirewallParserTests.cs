using Microsoft.Extensions.Time.Testing;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class FirewallParserTests
{
    private readonly FakeTimeProvider _time = new();

    [Theory]
    [InlineData("[UFW BLOCK] IN=eth0 OUT= MAC=00:11 SRC=203.0.113.7 DST=10.0.0.5 LEN=60 TTL=50 PROTO=TCP SPT=40000 DPT=445 WINDOW=1024 RES=0x00 SYN URGP=0", "tcp/445")]
    [InlineData("filter_IN_public_REJECT: IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=UDP SPT=40000 DPT=161 LEN=8", "udp/161")]
    [InlineData("[UFW BLOCK] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=40000 DPT=80 WINDOW=1024 FIN PSH URGP=0", "tcp/80")]
    public void Refused_connections_are_found_in_the_kernel_log(string message, string port)
    {
        var blocked = Kernel(message)!;

        Assert.Equal(("net.blocked", "203.0.113.7", port), (blocked.Type, blocked.SourceIp, blocked.Target));
    }

    [Theory]
    // Late answers to connections this machine opened itself
    [InlineData("[UFW BLOCK] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=443 DPT=51234 WINDOW=0 ACK RST URGP=0")]
    [InlineData("[UFW BLOCK] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=UDP SPT=53 DPT=51234 LEN=100")]
    // This machine is the source
    [InlineData("[UFW BLOCK] IN= OUT=eth0 SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=40000 DPT=25 SYN URGP=0")]
    [InlineData("[UFW ALLOW] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=40000 DPT=25 SYN URGP=0")]
    [InlineData("[UFW AUDIT] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=40000 DPT=25 SYN URGP=0")]
    [InlineData("[UFW BLOCK] IN=eth0 OUT= SRC=203.0.113.7 DST=224.0.0.1 PROTO=UDP SPT=40000 DPT=1900 LEN=8")]
    [InlineData("[UFW BLOCK] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=ICMP TYPE=8 CODE=0")]
    [InlineData("usb 1-1: new high-speed USB device number 2")]
    public void Everything_else_is_ignored(string message) => Assert.Null(Kernel(message));

    // Otherwise a flood would fill the database with copies of one fact.
    [Fact]
    public void The_same_port_is_only_reported_again_after_a_while()
    {
        var parser = new KernelFirewallParser(new BlockedConnections(_time));
        const string Message = "[UFW BLOCK] IN=eth0 OUT= SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=1 DPT=445 SYN URGP=0";

        Assert.NotNull(parser.Parse(Message, _time.GetUtcNow(), "1"));
        Assert.Null(parser.Parse(Message, _time.GetUtcNow(), "2"));
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.NotNull(parser.Parse(Message, _time.GetUtcNow(), "3"));
    }

    [Fact]
    public void Refused_connections_are_found_in_the_log_of_Windows()
    {
        var blocked = Windows("2026-01-01 12:00:00 DROP TCP 203.0.113.7 10.0.0.5 50000 445 52 S 123 0 64240 - - - RECEIVE 4")!;

        Assert.Equal(("203.0.113.7", "tcp/445"), (blocked.SourceIp, blocked.Target));
        Assert.Equal(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local), blocked.OccurredAtUtc.LocalDateTime);
    }

    [Theory]
    [InlineData("2026-01-01 12:00:00 ALLOW TCP 203.0.113.7 10.0.0.5 50000 445 52 S 123 0 64240 - - - RECEIVE 4")]
    [InlineData("2026-01-01 12:00:00 DROP TCP 203.0.113.7 10.0.0.5 50000 445 52 S 123 0 64240 - - - SEND 4")]
    [InlineData("2026-01-01 12:00:00 DROP TCP 203.0.113.7 10.0.0.5 443 51234 52 AR 123 0 64240 - - - RECEIVE 4")]
    [InlineData("2026-01-01 12:00:00 DROP UDP fe80::1 ff02::fb 5353 5353 52 - - - - - - - RECEIVE 4")]
    public void Everything_else_in_the_log_of_Windows_is_ignored(string line)
    {
        Assert.Null(Windows(line));
        Assert.True(WindowsParser().IsIrrelevant(line));
    }

    private CollectedEvent? Kernel(string message) =>
        new KernelFirewallParser(new BlockedConnections(_time)).Parse(message, _time.GetUtcNow(), "1");

    private CollectedEvent? Windows(string line) => WindowsParser().Parse(line, "1");

    private WindowsFirewallLogParser WindowsParser()
    {
        var parser = new WindowsFirewallLogParser(new BlockedConnections(_time));
        parser.ReadHeader("#Version: 1.5");
        parser.ReadHeader("#Fields: date time action protocol src-ip dst-ip src-port dst-port size tcpflags tcpsyn tcpack tcpwin icmptype icmpcode info path pid");
        return parser;
    }
}
