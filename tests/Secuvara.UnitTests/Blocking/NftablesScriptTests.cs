using System.Net;
using Secuvara.Sensor.Blocking;

namespace Secuvara.UnitTests.Blocking;

public sealed class NftablesScriptTests
{
    [Fact]
    public void Without_blocks_only_its_own_table_is_deleted() =>
        Assert.Equal("table inet secuvara\ndelete table inet secuvara\n", NftablesScript.Create([]));

    [Fact]
    public void Every_block_ends_by_itself()
    {
        var script = NftablesScript.Create(
        [
            new BlockedAddress(IPAddress.Parse("203.0.113.7"), TimeSpan.FromHours(1)),
            new BlockedAddress(IPAddress.Parse("2001:db8::7"), TimeSpan.FromMilliseconds(5)),
        ]);

        Assert.Contains("elements = { 203.0.113.7 timeout 3600s }", script, StringComparison.Ordinal);
        Assert.Contains("elements = { 2001:db8::7 timeout 1s }", script, StringComparison.Ordinal);
        Assert.Contains("hook input", script, StringComparison.Ordinal);
        Assert.Contains("hook forward", script, StringComparison.Ordinal);
    }
}
