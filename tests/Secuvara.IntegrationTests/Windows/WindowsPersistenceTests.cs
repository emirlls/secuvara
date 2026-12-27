using System.Runtime.Versioning;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;
using Secuvara.Sensor.Windows;

namespace Secuvara.IntegrationTests.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsPersistenceTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void A_command_that_Windows_runs_by_itself_is_described()
    {
        var entry = WindowsWmiAutorun.ToEntry("here", "CommandLineEventConsumer", Properties(new()
        {
            ["Name"] = "Updater",
            ["ExecutablePath"] = @"C:\Temp\x.exe",
            ["CommandLineTemplate"] = "x.exe --run",
            // Everybody, who is not a person
            ["CreatorSID"] = new byte[] { 1, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0 },
        }))!;

        Assert.Equal(("Updater", @"C:\Temp\x.exe x.exe --run", null), (entry.Name, entry.Command, entry.Owner));
        Assert.Equal("host.wmi-consumer-added", entry.Type);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void A_script_that_Windows_runs_by_itself_is_described() =>
        Assert.Equal(
            "VBScript: MsgBox 1",
            WindowsWmiAutorun.ToEntry("here", "ActiveScriptEventConsumer", Properties(new()
            {
                ["Name"] = "Updater",
                ["ScriptingEngine"] = "VBScript",
                ["ScriptText"] = "MsgBox 1",
            }))!.Command);

    // Every Windows has one of these.
    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void A_consumer_that_only_writes_to_a_log_is_ignored() =>
        Assert.Null(WindowsWmiAutorun.ToEntry("here", "NTEventLogEventConsumer", Properties([])));

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void The_real_subscriptions_can_be_read_or_the_reason_is_known()
    {
        try
        {
            Assert.All(WindowsWmiAutorun.Read(), entry => Assert.NotEmpty(entry.Command));
        }
        catch (LogSourceException exception)
        {
            Assert.Equal(SourceState.PermissionDenied, exception.State);
            Assert.False(Environment.IsPrivilegedProcess);
        }
    }

    [Theory(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    [InlineData("System", SourceState.Working)]
    [InlineData("Secuvara-Does-Not-Exist", SourceState.NotConfigured)]
    public void Whether_Sysmon_writes_a_log_is_found_out(string log, SourceState state) =>
        Assert.Equal(state, WindowsSysmon.FindState(log));

    private static Func<string, object?> Properties(Dictionary<string, object?> values) => values.GetValueOrDefault;
}
