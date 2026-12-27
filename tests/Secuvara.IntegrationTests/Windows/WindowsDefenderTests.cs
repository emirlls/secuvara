using System.Runtime.Versioning;
using Secuvara.Sensor.Windows;

namespace Secuvara.IntegrationTests.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsDefenderTests
{
    [Theory]
    [InlineData("Normal", true, "On")]
    [InlineData("Normal", false, "Off")]
    [InlineData("Passive Mode", false, "NotInCharge")]
    [InlineData("EDR Block Mode", false, "NotInCharge")]
    [InlineData("Not running", false, "NotInCharge")]
    [InlineData(null, null, "NotInCharge")]
    public void Only_a_machine_that_Defender_should_protect_counts(string? mode, bool? isOn, string expected) =>
        Assert.Equal(expected, WindowsDefender.Judge(mode, isOn).ToString());

    [Fact]
    public void This_machine_answers() => Assert.True(Enum.IsDefined(WindowsDefender.FindProtection()));
}
