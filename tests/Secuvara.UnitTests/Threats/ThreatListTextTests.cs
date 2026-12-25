using Secuvara.Application.Threats;

namespace Secuvara.UnitTests.Threats;

public sealed class ThreatListTextTests
{
    [Fact]
    public void Comments_and_what_follows_an_address_are_skipped() =>
        Assert.Equal(
            ["1.10.16.0/20", "192.0.2.1/32", "192.0.2.2/32", "2001:db8::/32"],
            ThreatListText.Parse("# List\r\n; more\r\n\r\n1.10.16.0/20 ; SBL256894\r\n192.0.2.1\t12\r\n192.0.2.2,scan\r\n2001:db8::/32")!
                .Select(network => network.ToString()));

    [Theory]
    [InlineData("")]
    [InlineData("# nothing listed")]
    [InlineData("<html>\n<body>\nSign in\n192.0.2.1\n</body>")]
    [InlineData("42\n43\n44")]
    public void Something_else_than_a_list_is_refused(string text) => Assert.Null(ThreatListText.Parse(text));

    [Theory]
    [InlineData("0.0.0.0/0")]
    [InlineData("0.0.0.0/1")]
    [InlineData("::/0")]
    public void A_network_of_half_the_internet_is_left_out(string network) =>
        Assert.Equal(2, ThreatListText.Parse($"192.0.2.1\n192.0.2.2\n{network}")!.Count);
}
