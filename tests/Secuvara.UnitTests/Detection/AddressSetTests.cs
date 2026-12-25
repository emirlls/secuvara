using System.Net;
using Secuvara.Domain.Detection;

namespace Secuvara.UnitTests.Detection;

public sealed class AddressSetTests
{
    private static readonly AddressSet s_set = new(
        new[] { "192.0.2.1/32", "198.51.100.128/26", "203.0.112.0/20", "2001:db8:1::/48" }.Select(IPNetwork.Parse));

    [Theory]
    [InlineData("192.0.2.1", true)]
    [InlineData("::ffff:192.0.2.1", true)]
    [InlineData("192.0.2.2", false)]
    [InlineData("198.51.100.127", false)]
    [InlineData("198.51.100.128", true)]
    [InlineData("198.51.100.191", true)]
    [InlineData("198.51.100.192", false)]
    [InlineData("203.0.127.255", true)]
    [InlineData("203.0.128.0", false)]
    [InlineData("2001:db8:1:2::3", true)]
    [InlineData("2001:db8:2::", false)]
    public void Finds_addresses_in_its_networks(string address, bool expected) =>
        Assert.Equal(expected, s_set.Contains(IPAddress.Parse(address)));
}
