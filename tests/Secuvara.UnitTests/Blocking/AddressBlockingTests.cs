using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Blocking;
using BlockedAddress = Secuvara.Sensor.Blocking.BlockedAddress;

namespace Secuvara.UnitTests.Blocking;

public sealed class AddressBlockingTests
{
    private const string Attacker = "203.0.113.7";

    private readonly FakeTimeProvider _time = new();
    private readonly FakeFirewall _firewall = new();
    private readonly AddressBlocking _blocking;

    public AddressBlockingTests() => _blocking = Create(_firewall);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_the_consent_of_an_administrator_nothing_happens()
    {
        var blocking = Create();
        await blocking.StartAsync(Token);

        Assert.False(await blocking.UpdateAsync([Block(Attacker)], Token));
        Assert.Equal(BlockingState.TurnedOff, blocking.State);
        Assert.Empty(blocking.Addresses);
    }

    [Fact]
    public async Task What_an_earlier_run_left_is_removed_at_the_start()
    {
        await _blocking.StartAsync(Token);

        Assert.Empty(Assert.Single(_firewall.Calls));
        Assert.Equal(BlockingState.Working, _blocking.State);
    }

    [Fact]
    public async Task Only_changes_reach_the_firewall()
    {
        await _blocking.StartAsync(Token);

        Assert.True(await _blocking.UpdateAsync([Block(Attacker)], Token));
        _time.Advance(TimeSpan.FromSeconds(10));
        Assert.False(await _blocking.UpdateAsync([Block(Attacker, 60 - (10.0 / 60))], Token));
        Assert.Equal(2, _firewall.Calls.Count);

        Assert.True(await _blocking.UpdateAsync([Block(Attacker, 120)], Token));
        Assert.True(await _blocking.UpdateAsync([], Token));
        Assert.Equal([[], [Attacker], [Attacker], []], _firewall.Calls);
    }

    [Fact]
    public async Task Rules_that_somebody_else_removed_come_back()
    {
        await _blocking.UpdateAsync([Block(Attacker, 60)], Token);
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.False(await _blocking.UpdateAsync([Block(Attacker, 55)], Token));

        Assert.Equal([[Attacker], [Attacker]], _firewall.Calls);
    }

    // A server in the wrong hands must not be able to cut off the machines of the company.
    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.1")]
    [InlineData("127.0.0.1")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("fe80::1")]
    [InlineData("255.255.255.255")]
    [InlineData("198.51.100.1")]
    [InlineData("0.0.0.0/0")]
    [InlineData("nonsense")]
    public async Task Some_addresses_are_never_refused(string address)
    {
        await _blocking.UpdateAsync([Block(address), Block(Attacker)], Token);

        Assert.Equal([Attacker], Assert.Single(_firewall.Calls));
    }

    [Fact]
    public async Task Blocks_end_while_the_server_is_away()
    {
        await _blocking.UpdateAsync([Block(Attacker, 60), Block("203.0.113.8", 120)], Token);

        _time.Advance(TimeSpan.FromMinutes(61));
        await _blocking.ExpireAsync(Token);

        Assert.Equal(["203.0.113.8"], _firewall.Calls[^1]);
    }

    [Fact]
    public async Task A_failure_is_reported_and_tried_again()
    {
        _firewall.Error = new NoFirewallException("none");
        Assert.False(await _blocking.UpdateAsync([Block(Attacker)], Token));
        Assert.Equal(BlockingState.NoFirewall, _blocking.State);
        Assert.Empty(_blocking.Addresses);

        _firewall.Error = new InvalidOperationException();
        await _blocking.UpdateAsync([Block(Attacker)], Token);
        Assert.Equal(BlockingState.Failed, _blocking.State);

        _firewall.Error = null;
        Assert.True(await _blocking.UpdateAsync([Block(Attacker)], Token));
        Assert.Equal([Attacker], _blocking.Addresses);
    }

    [Fact]
    public async Task Nothing_stays_when_the_sensor_stops()
    {
        await _blocking.UpdateAsync([Block(Attacker)], Token);

        await _blocking.StopAsync(Token);

        Assert.Empty(_firewall.Calls[^1]);
    }

    private AddressBlocking Create(params IAddressFirewall[] firewalls) =>
        new(firewalls, new ServerHost("198.51.100.1"), _time, NullLogger<AddressBlocking>.Instance);

    private static Block Block(string address, double minutes = 60) =>
        new() { Address = address, Remaining = TimeSpan.FromMinutes(minutes).ToDuration() };

    private sealed class FakeFirewall : IAddressFirewall
    {
        public List<string[]> Calls { get; } = [];

        public Exception? Error { get; set; }

        public Task ApplyAsync(IReadOnlyList<BlockedAddress> blocked, CancellationToken cancellationToken)
        {
            if (Error is not null)
            {
                throw Error;
            }

            Calls.Add([.. blocked.Select(b => b.Address.ToString())]);
            return Task.CompletedTask;
        }
    }
}
