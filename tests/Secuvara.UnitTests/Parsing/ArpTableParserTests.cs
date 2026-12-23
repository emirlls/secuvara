using Secuvara.Sensor.Network;

namespace Secuvara.UnitTests.Parsing;

public sealed class ArpTableParserTests
{
    [Fact]
    public void Reads_the_table_of_the_linux_kernel() =>
        Assert.Equal(
            [new NetworkNeighbor("eth0", "172.23.96.1", "00:15:5d:12:34:56")],
            ArpTableParser.Parse(
            [
                "IP address       HW type     Flags       HW address            Mask     Device",
                "172.23.96.1      0x1         0x2         00:15:5d:12:34:56     *        eth0",
                // Asked for, but nobody answered.
                "172.23.96.9      0x1         0x0         00:00:00:00:00:00     *        eth0",
                "10.8.0.2         0x20        0x2         00:15:5d:12:34:56     *        ib0",
                "",
            ]));

    // Containers come and go, and each new one may get the address of an old one.
    [Theory]
    [InlineData("docker0")]
    [InlineData("br-0123456789ab")]
    [InlineData("virbr0")]
    [InlineData("cni0")]
    public void Ignores_networks_that_exist_only_inside_the_machine(string device) =>
        Assert.Empty(ArpTableParser.Parse(
            [$"172.17.0.2       0x1         0x2         02:42:ac:11:00:02     *        {device}"]));
}
