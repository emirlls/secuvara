using Secuvara.Contracts.Remote;

namespace Secuvara.UnitTests.Remote;

public sealed class ServerAddressTests
{
    [Theory]
    [InlineData("10.0.0.5", "10.0.0.5", 8471, "10.0.0.5:8471")]
    [InlineData("10.0.0.5:9000", "10.0.0.5", 9000, "10.0.0.5:9000")]
    [InlineData(" secuvara.example ", "secuvara.example", 8471, "secuvara.example:8471")]
    [InlineData("secuvara.example:443", "secuvara.example", 443, "secuvara.example:443")]
    [InlineData("2001:db8::7", "2001:db8::7", 8471, "[2001:db8::7]:8471")]
    [InlineData("[2001:db8::7]:9000", "2001:db8::7", 9000, "[2001:db8::7]:9000")]
    public void Reads_what_people_write(string text, string host, int port, string normal)
    {
        Assert.True(ServerAddress.TryParse(text, out var address));
        Assert.Equal(host, address.Host);
        Assert.Equal(port, address.Port);
        Assert.Equal(normal, address.ToString());
        Assert.Equal(port, address.Uri.Port);
        Assert.True(ServerAddress.TryParse(normal, out var again));
        Assert.Equal(address, again);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://secuvara.example")]
    [InlineData("secuvara.example/path")]
    [InlineData("secuvara.example/")]
    [InlineData("user@secuvara.example")]
    [InlineData("secuvara.example:0")]
    [InlineData("secuvara.example:70000")]
    [InlineData("two words")]
    [InlineData("a\nb")]
    public void Refuses_the_rest(string? text) => Assert.False(ServerAddress.TryParse(text, out _));
}
