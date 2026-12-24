using Secuvara.Domain.Events;
using Secuvara.Domain.Network;
using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Network;

public sealed class NetworkMapTests
{
    private const string Gateway = "192.168.1.1";
    private const string Server = "192.168.1.20";
    private const string Router = "00:00:5e:00:01:01";
    private const string Backup = "00:00:5e:00:01:02";
    private const string Attacker = "66:66:66:66:66:66";

    private static readonly DateTimeOffset s_start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private NetworkMap _map = new(JoinedSensor.LocalId, [], []);
    private int _minute;

    [Fact]
    public void The_first_gateway_awaits_approval_without_an_alarm()
    {
        Assert.Empty(Observe(Router));
        Assert.Equal(GatewayState.AwaitingApproval, State());
    }

    [Fact]
    public void A_gateway_with_other_hardware_is_reported_even_before_anybody_approved_one()
    {
        Observe(Router);

        Assert.Contains(EventTypes.GatewayChanged, Observe(Attacker));
        Assert.Equal(GatewayState.Unexpected, State());
        Assert.DoesNotContain(EventTypes.GatewayChanged, Observe(Router));
        Assert.Equal(GatewayState.AwaitingApproval, State());
    }

    [Fact]
    public void A_gateway_is_reported_once_until_it_changes_again()
    {
        Approve(Router);
        Observe(Router);

        Assert.Contains(EventTypes.GatewayChanged, Observe(Attacker));
        Assert.Empty(Observe(Attacker));
        Assert.DoesNotContain(EventTypes.GatewayChanged, Observe(Router));
        Assert.Contains(EventTypes.GatewayChanged, Observe(Attacker));
    }

    [Fact]
    public void An_unapproved_gateway_is_reported_when_it_is_seen_for_the_first_time()
    {
        Approve(Router);

        Assert.Equal([EventTypes.GatewayChanged], Observe(Attacker));
    }

    [Fact]
    public void An_approved_backup_is_never_reported()
    {
        Approve(Router, Backup);
        Observe(Router);

        for (var i = 0; i < 5; i++)
        {
            Assert.Empty(Observe(Backup));
            Assert.Empty(Observe(Router));
        }

        Assert.Equal(GatewayState.Approved, State());
    }

    // Several sensors may be in the same network. One approval is enough for all of them.
    [Fact]
    public void An_approval_for_another_sensor_counts_for_the_same_hardware()
    {
        ApproveElsewhere(Router);
        Observe(Router);

        Assert.Equal(GatewayState.Approved, State());
        Assert.Contains(EventTypes.GatewayChanged, Observe(Attacker));
    }

    // Or they are in different networks, both of which have a gateway at 192.168.1.1.
    [Fact]
    public void An_approval_for_another_sensor_is_no_alarm_for_other_hardware()
    {
        ApproveElsewhere(Router);

        Assert.Empty(Observe(Backup));
        Assert.Equal(GatewayState.AwaitingApproval, State());
    }

    [Fact]
    public void Approving_the_new_hardware_ends_the_alarm()
    {
        Approve(Router);
        Observe(Router);
        Observe(Attacker);

        Approve(Router, Attacker);

        Assert.Equal(GatewayState.Approved, State());
        Assert.Empty(Observe(Attacker));
    }

    [Fact]
    public void A_withdrawn_approval_is_reported()
    {
        Approve(Router, Backup);
        Observe(Backup);

        Approve(Router);

        Assert.Equal([EventTypes.GatewayChanged], Observe(Backup));
    }

    [Fact]
    public void Another_device_with_the_hardware_of_the_gateway_is_reported_once()
    {
        Observe(Router, Neighbor(Server, Attacker));

        var changes = _map.Observe([GatewayWith(Attacker), Neighbor(Server, Attacker)], Now());

        Assert.Equal(Server, Assert.Single(changes, change => change.Type == EventTypes.GatewayShared).Address);
        Assert.Empty(Observe(Attacker, Neighbor(Server, Attacker)));
    }

    [Fact]
    public void A_gateway_with_two_addresses_is_not_a_second_device() =>
        Assert.Empty(Observe(Router, Neighbor("192.168.1.2", Router) with { IsGateway = true }));

    [Fact]
    public void The_same_hardware_in_another_network_is_not_a_second_device() =>
        Assert.Empty(Observe(Router, Neighbor(Server, Router) with { Interface = "eth1" }));

    [Fact]
    public void A_device_that_moved_is_reported_with_both_addresses()
    {
        Observe(Router, Neighbor(Server, Backup));

        var change = Assert.Single(_map.Observe([GatewayWith(Router), Neighbor(Server, Attacker)], Now()));

        Assert.Equal(EventTypes.AddressChanged, change.Type);
        Assert.Contains(Backup, change.Description, StringComparison.Ordinal);
        Assert.Contains(Attacker, change.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Remembers_when_a_device_was_seen()
    {
        Observe(Router);
        Observe(Router);

        var device = Assert.Single(_map.Devices);
        Assert.Equal(s_start, device.FirstSeenAtUtc);
        Assert.Equal(s_start.AddMinutes(1), device.LastSeenAtUtc);
    }

    [Theory]
    [InlineData("00-00-5E-00-01-01", Router)]
    [InlineData("00:00:5e:00:01:01", Router)]
    [InlineData("00005E000101", null)]
    [InlineData("00:00:5e:00:01", null)]
    [InlineData("0g:00:5e:00:01:01", null)]
    [InlineData("ff:ff:ff:ff:ff:ff", null)]
    [InlineData("01:00:5e:00:00:01", null)]
    [InlineData("00:00:00:00:00:00", null)]
    [InlineData("", null)]
    public void Accepts_addresses_of_single_devices(string text, string? expected) =>
        Assert.Equal(expected, HardwareAddress.Normalize(text));

    private static Neighbor GatewayWith(string mac) => Neighbor(Gateway, mac) with { IsGateway = true };

    private static Neighbor Neighbor(string address, string mac) => new("eth0", address, mac, IsGateway: false);

    private DateTimeOffset Now() => s_start.AddMinutes(_minute++);

    private GatewayState? State() => _map.StateOf(_map.Devices.Single(device => device.IsGateway));

    // What was approved is loaded anew for every observation.
    private void Approve(params string[] macs) => _map = new NetworkMap(
        JoinedSensor.LocalId,
        _map.Devices,
        [.. macs.Select(mac => new GatewayApproval(JoinedSensor.LocalId, Gateway, mac, "admin", s_start))]);

    private void ApproveElsewhere(string mac) => _map = new NetworkMap(
        JoinedSensor.LocalId, _map.Devices, [new GatewayApproval(SensorId: 7, Gateway, mac, "admin", s_start)]);

    private IEnumerable<string> Observe(string gatewayMac, params Neighbor[] others) =>
        [.. _map.Observe([GatewayWith(gatewayMac), .. others], Now()).Select(change => change.Type)];
}
