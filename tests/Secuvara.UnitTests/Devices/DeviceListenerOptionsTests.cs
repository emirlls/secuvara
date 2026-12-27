using System.Net;
using Secuvara.Contracts.Startup;

namespace Secuvara.UnitTests.Devices;

public sealed class DeviceListenerOptionsTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"secuvara-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void Nobody_is_listened_to_without_the_section() => Assert.Null(Read("{}"));

    [Fact]
    public void Devices_are_read_from_the_file()
    {
        var listening = Read("""
            { "devices": { "address": "10.0.0.5", "from": [
                { "address": "10.0.0.1", "name": "router" }, { "address": "2001:db8::1", "name": "firewall" } ] } }
            """)!;

        Assert.Equal(new IPEndPoint(IPAddress.Parse("10.0.0.5"), 5514), listening.Endpoint);
        Assert.Equal("router", listening.Names[IPAddress.Parse("10.0.0.1")]);
        Assert.Equal("firewall", listening.Names[IPAddress.Parse("2001:db8:0::1")]);
    }

    [Theory]
    [InlineData("""{ "from": [ { "address": "10.0.0.1", "name": "router" } ] }""", "needs an 'address'")]
    [InlineData("""{ "address": "10.0.0.5" }""", "'from'")]
    [InlineData("""{ "address": "all", "from": [ { "address": "10.0.0.1", "name": "router" } ] }""", "'all'")]
    [InlineData("""{ "address": "10.0.0.5", "port": 70000, "from": [ { "address": "10.0.0.1", "name": "a" } ] }""", "70000")]
    [InlineData("""{ "address": "10.0.0.5", "from": [ { "address": "router", "name": "router" } ] }""", "'router'")]
    [InlineData("""{ "address": "10.0.0.5", "from": [ { "address": "10.0.0.1" } ] }""", "'name'")]
    [InlineData("""{ "address": "10.0.0.5", "from": [ { "address": "10.0.0.1", "name": "my router" } ] }""", "'name'")]
    [InlineData("""{ "address": "10.0.0.5", "from": [ { "address": "10.0.0.1", "name": "a" }, { "address": "10.0.0.1", "name": "b" } ] }""", "twice")]
    [InlineData("""{ "address": "10.0.0.5", "from": [ { "address": "10.0.0.1", "name": "a" }, { "address": "10.0.0.2", "name": "A" } ] }""", "twice")]
    public void Mistakes_are_explained(string section, string expected) =>
        Assert.Contains(
            expected,
            Assert.Throws<InvalidStartupFileException>(() => Read($$"""{ "devices": {{section}} }""")).Message,
            StringComparison.Ordinal);

    private DeviceListening? Read(string content)
    {
        File.WriteAllText(_file, content);
        return StartupFile.Load(_file).Devices.Read();
    }
}
