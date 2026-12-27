using Secuvara.Domain.Devices;
using Secuvara.Domain.Events;

namespace Secuvara.UnitTests.Devices;

/// <summary>The messages follow the documentation of the manufacturers.</summary>
public sealed class DeviceMessageTests
{
    private const string Attacker = "203.0.113.7";

    [Theory]
    [InlineData("<4>Dec 27 10:00:00 openwrt kernel: [ 1.2] reject wan in: IN=eth1 OUT= MAC=aa:bb SRC=203.0.113.7 DST=198.51.100.1 LEN=60 TTL=50 PROTO=TCP SPT=40000 DPT=22 WINDOW=1024 SYN URGP=0")]
    [InlineData("<4>Dec 27 10:00:00 edge kernel: [WAN_LOCAL-default-D]IN=eth0 OUT= MAC=aa:bb SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=40000 DPT=22 SYN")]
    [InlineData("<4>Dec 27 10:00:00 udm kernel: [WAN_IN-D-2147483647] DESCR=\"[WAN_IN]Block\" IN=eth8 OUT=br0 MAC=aa SRC=203.0.113.7 DST=10.0.0.5 PROTO=TCP SPT=40000 DPT=22 SYN")]
    [InlineData("<134>Dec 27 10:00:00 filterlog[123]: 5,,,1000000103,em0,match,block,in,4,0x0,,64,1,0,none,6,tcp,60,203.0.113.7,198.51.100.1,40000,22,0,S,1,,1024,,mss")]
    [InlineData("<134>1 2026-12-27T10:00:00+03:00 OPNsense.localdomain filterlog 123 - [meta sequenceId=\"7\"] 5,,,abc,em0,match,block,in,4,0x0,,64,1,0,none,6,tcp,60,203.0.113.7,198.51.100.1,40000,22,0,S,1,,1024,,mss")]
    [InlineData("firewall,info DROP input: in:ether1 out:(unknown 0), connection-state:new src-mac aa:bb, proto TCP (SYN), 203.0.113.7:40000->198.51.100.1:22, len 60")]
    [InlineData("<189>date=2026-12-27 time=10:00:00 devname=\"FG\" logid=\"0000000013\" type=\"traffic\" subtype=\"forward\" srcip=203.0.113.7 srcport=40000 dstip=198.51.100.1 dstport=22 proto=6 action=\"deny\" policyid=0")]
    [InlineData("<164>Dec 27 2026 10:00:00: %ASA-4-106023: Deny tcp src outside:203.0.113.7/40000 dst inside:10.0.0.5/22 by access-group \"in\" [0x0, 0x0]")]
    [InlineData("<190>45: *Dec 27 10:00:00.123: %SEC-6-IPACCESSLOGP: list 101 denied tcp 203.0.113.7(40000) -> 198.51.100.1(22), 1 packet")]
    public void A_refused_connection_names_the_address_and_the_port(string message) =>
        Assert.Equal(new DeviceFact(EventTypes.ConnectionBlocked, Attacker, Port: "tcp/22"), DeviceMessage.Read(message));

    [Fact]
    public void The_new_protocol_is_understood() => Assert.Equal(
        new DeviceFact(EventTypes.ConnectionBlocked, "2001:db8::7", Port: "udp/161"),
        DeviceMessage.Read("<134>Dec 27 10:00:00 filterlog[1]: 5,,,1,em0,match,block,in,6,0x00,0x0,64,udp,17,50,2001:db8::7,2001:db8:1::1,40000,161,42"));

    [Theory]
    // Allowed
    [InlineData("kernel: [WAN_IN-10-A]IN=eth0 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=40000 DPT=22 SYN")]
    [InlineData("kernel: [LAN_IN-A-2000] IN=eth0 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=40000 DPT=22 SYN")]
    [InlineData("kernel: ACCEPT wan in: IN=eth0 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=40000 DPT=22 SYN")]
    [InlineData("filterlog[1]: 5,,,1,em0,match,pass,in,4,0x0,,64,1,0,none,6,tcp,60,203.0.113.7,198.51.100.1,40000,22,0,S,1,,1024,,")]
    [InlineData("firewall,info input: in:ether1 out:(unknown 0), proto TCP (SYN), 203.0.113.7:40000->198.51.100.1:22, len 60")]
    [InlineData("logid=\"0000000013\" type=\"traffic\" srcip=203.0.113.7 srcport=40000 dstip=198.51.100.1 dstport=22 proto=6 action=\"accept\"")]
    // From the inside
    [InlineData("kernel: DROP out: IN= OUT=eth0 SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=40000 DPT=22 SYN")]
    [InlineData("filterlog[1]: 5,,,1,em0,match,block,out,4,0x0,,64,1,0,none,6,tcp,60,203.0.113.7,198.51.100.1,40000,22,0,S,1,,1024,,")]
    // Answers, broadcasts and other protocols
    [InlineData("kernel: DROP wan in: IN=eth0 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=TCP SPT=443 DPT=40000 ACK")]
    [InlineData("kernel: DROP wan in: IN=eth0 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=UDP SPT=53 DPT=40000")]
    [InlineData("kernel: DROP wan in: IN=eth0 OUT= SRC=203.0.113.7 DST=224.0.0.251 PROTO=UDP SPT=5353 DPT=5353")]
    [InlineData("kernel: DROP wan in: IN=eth0 OUT= SRC=203.0.113.7 DST=198.51.100.1 PROTO=ICMP TYPE=8")]
    [InlineData("filterlog[1]: 5,,,1,em0,match,block,in,4,0x0,,64,1,0,none,6,tcp,60,203.0.113.7,198.51.100.1,443,40000,0,FA,1,,1024,,")]
    // Broken or about something else
    [InlineData("filterlog[1]: 5,,,1,em0,match,block,in,4,0x0")]
    [InlineData("filterlog[1]: 5,,,1,em0,match,block,in,4,0x0,,64,1,0,none,6,tcp,60,nonsense,198.51.100.1,40000,22,0,S")]
    [InlineData("dnsmasq-dhcp[1]: DHCPACK(br-lan) 192.168.1.5 aa:bb phone")]
    [InlineData("")]
    public void Everything_else_is_ignored(string message) => Assert.Null(DeviceMessage.Read(message));

    [Theory]
    [InlineData("<38>Dec 27 10:00:00 gw sshd[1]: Failed password for root from 203.0.113.7 port 4000 ssh2")]
    [InlineData("<38>Dec 27 10:00:00 gw sshd-session[1]: Failed password for invalid user root from 203.0.113.7 port 4000 ssh2")]
    [InlineData("<38>1 2026-12-27T10:00:00+03:00 gw sshd 1 - - Failed password for root from 203.0.113.7 port 4000 ssh2")]
    [InlineData("<36>Dec 27 10:00:00 openwrt dropbear[1]: Bad password attempt for 'root' from 203.0.113.7:4000")]
    [InlineData("<28>Dec 27 10:00:00 MikroTik system,error,critical login failure for user root from 203.0.113.7 via ssh")]
    [InlineData("logid=\"0100032002\" type=\"event\" subtype=\"system\" user=\"root\" srcip=203.0.113.7 action=\"login\" status=\"failed\"")]
    [InlineData("<188>45: Dec 27 10:00:00: %SEC_LOGIN-4-LOGIN_FAILED: Login failed [user: root] [Source: 203.0.113.7] [localport: 22] [Reason: Login Authentication Failed] at 10:00:00 UTC")]
    [InlineData("<166>Dec 27 2026 10:00:00: %ASA-6-605004: Login denied from 203.0.113.7/4000 to outside:198.51.100.1/ssh for user \"root\"")]
    public void A_refused_login_names_the_address_and_the_account(string message) =>
        Assert.Equal(new DeviceFact(EventTypes.AuthenticationFailure, Attacker, "root"), DeviceMessage.Read(message));

    [Theory]
    [InlineData("<38>Dec 27 10:00:00 gw sshd[1]: Accepted publickey for root from 203.0.113.7 port 4000 ssh2: ED25519 SHA256:abc")]
    [InlineData("<36>Dec 27 10:00:00 openwrt dropbear[1]: Password auth succeeded for 'root' from 203.0.113.7:4000")]
    [InlineData("<30>Dec 27 10:00:00 MikroTik system,info,account user root logged in from 203.0.113.7 via winbox")]
    [InlineData("logid=\"0100032001\" type=\"event\" subtype=\"system\" user=\"root\" srcip=203.0.113.7 action=\"login\" status=\"success\"")]
    [InlineData("<189>45: Dec 27 10:00:00: %SEC_LOGIN-5-LOGIN_SUCCESS: Login Success [user: root] [Source: 203.0.113.7] [localport: 22] at 10:00:00 UTC")]
    [InlineData("<166>Dec 27 2026 10:00:00: %ASA-6-605005: Login permitted from 203.0.113.7/4000 to outside:198.51.100.1/ssh for user \"root\"")]
    public void A_login_names_the_address_and_the_account(string message) =>
        Assert.Equal(new DeviceFact(EventTypes.AuthenticationSuccess, Attacker, "root"), DeviceMessage.Read(message));

    [Fact]
    public void Unknown_accounts_have_no_name() => Assert.Equal(
        new DeviceFact(EventTypes.AuthenticationFailure, Attacker),
        DeviceMessage.Read("dropbear[1]: Login attempt for nonexistent user from 203.0.113.7:4000"));

    // Whoever tries to log in chooses the name, and could blame somebody else with it.
    [Theory]
    [InlineData("sshd[1]: Failed password for invalid user x from 192.0.2.1 port 1 ssh2 from 203.0.113.7 port 4000 ssh2")]
    [InlineData("dropbear[1]: Bad password attempt for 'x' from 192.0.2.1:1' from 203.0.113.7:4000")]
    [InlineData("login failure for user x from 192.0.2.1 via ssh from 203.0.113.7 via ssh")]
    [InlineData("login failure for user x logged in from 192.0.2.1 via ssh from 203.0.113.7 via ssh")]
    [InlineData("%SEC_LOGIN-4-LOGIN_FAILED: Login failed [user: x] [Source: 192.0.2.1] [localport: 1] [Source: 203.0.113.7] [localport: 22] [Reason: no]")]
    [InlineData("sshd[1]: Failed password for invalid user filterlog: 5,,,1,em0,match,block,in,4 from 203.0.113.7 port 4000 ssh2")]
    public void A_name_cannot_pretend_to_be_another_address(string message)
    {
        var fact = DeviceMessage.Read(message)!;

        Assert.Equal((EventTypes.AuthenticationFailure, Attacker), (fact.Type, fact.SourceIp));
    }
}
