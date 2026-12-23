using System.Net;
using Secuvara.Domain.Web;

namespace Secuvara.UnitTests.Web;

public sealed class ClientAddressTests
{
    private static readonly IPNetwork[] s_trusted = [IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("2001:db8::1/128")];

    [Theory]
    [InlineData("203.0.113.7", null, "203.0.113.7")]
    // Anybody can send this header, so it counts for nothing without a trusted proxy.
    [InlineData("203.0.113.7", "198.51.100.1", "203.0.113.7")]
    [InlineData("10.0.0.1", "198.51.100.1", "198.51.100.1")]
    [InlineData("::ffff:10.0.0.1", "198.51.100.1", "198.51.100.1")]
    [InlineData("2001:db8::1", "2001:db8::99", "2001:db8::99")]
    // Only the last part was written by the proxy. The client made up the rest.
    [InlineData("10.0.0.1", "1.1.1.1, 198.51.100.1", "198.51.100.1")]
    [InlineData("10.0.0.1", "1.1.1.1, 198.51.100.1, 10.0.0.2", "198.51.100.1")]
    [InlineData("10.0.0.1", "198.51.100.1:51234", "198.51.100.1")]
    [InlineData("10.0.0.1", "[2001:db8::99]:51234", "2001:db8::99")]
    [InlineData("10.0.0.1", "198.51.100.1, nonsense", "10.0.0.1")]
    [InlineData("10.0.0.1", "", "10.0.0.1")]
    [InlineData("10.0.0.1", "10.0.0.2", "10.0.0.2")]
    [InlineData("not an address", "198.51.100.1", null)]
    public void Believes_only_trusted_proxies(string peer, string? forwardedFor, string? expected) =>
        Assert.Equal(expected, ClientAddress.Resolve(peer, forwardedFor, s_trusted));
}
