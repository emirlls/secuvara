using Secuvara.Domain.Detection;

namespace Secuvara.UnitTests.Detection;

public sealed class SourceNetworkTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.0/24")]
    [InlineData("203.0.113.250", "203.0.113.0/24")]
    [InlineData("10.1.2.3", "10.1.2.0/24")]
    public void Addresses_of_one_quarter_network_share_a_key(string ip, string network) =>
        Assert.Equal(network, SourceNetwork.Of(ip));

    [Fact]
    public void Addresses_of_different_quarter_networks_differ() =>
        Assert.NotEqual(SourceNetwork.Of("203.0.113.7"), SourceNetwork.Of("203.0.114.7"));

    [Theory]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2::9", "2001:db8:1:2::/64")]
    public void Addresses_of_one_prefix_share_a_key(string ip, string network) =>
        Assert.Equal(network, SourceNetwork.Of(ip));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-address")]
    public void What_is_not_an_address_has_no_network(string? ip) => Assert.Null(SourceNetwork.Of(ip));
}
