using System.Diagnostics;
using System.Runtime.Versioning;
using Secuvara.Domain.Network;
using Secuvara.Sensor.Windows;

namespace Secuvara.IntegrationTests.Windows;

[SupportedOSPlatform("windows")]
public sealed class IpHelperNeighborTableTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public async Task Finds_the_same_devices_as_the_tool_of_windows()
    {
        var neighbors = new IpHelperNeighborTable().Read();

        using var arp = Process.Start(new ProcessStartInfo("arp", "-a") { RedirectStandardOutput = true })!;
        var output = await arp.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);

        Assert.All(neighbors, neighbor =>
        {
            Assert.Equal(neighbor.Mac, HardwareAddress.Normalize(neighbor.Mac));
            Assert.NotEmpty(neighbor.Interface);
        });
        Assert.All(
            neighbors.Where(neighbor => output.Contains($" {neighbor.Address} ", StringComparison.Ordinal)),
            neighbor => Assert.Contains(neighbor.Mac.Replace(':', '-'), output, StringComparison.Ordinal));
    }
}
