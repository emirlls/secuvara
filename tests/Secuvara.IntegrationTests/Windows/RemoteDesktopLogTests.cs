using System.Runtime.Versioning;
using Secuvara.Sensor.Windows;

namespace Secuvara.IntegrationTests.Windows;

[SupportedOSPlatform("windows")]
public sealed class RemoteDesktopLogTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    // The log is usually empty here. What matters is that Windows accepts the query.
    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void The_real_log_can_be_searched() =>
        Assert.NotNull(RemoteDesktopLog.Read(DateTimeOffset.UtcNow.AddYears(-10), DateTimeOffset.UtcNow));

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void Without_records_there_is_no_address() =>
        Assert.Null(RemoteDesktopLog.FindAddress(DateTimeOffset.UtcNow.AddYears(-10)));
}
