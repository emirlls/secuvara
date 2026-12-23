using Microsoft.Win32;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Windows;

/// <summary>Where the Windows firewall writes its log, which is turned off unless somebody turns it on.</summary>
internal static class WindowsFirewall
{
    private const string DefaultPath = @"%SystemRoot%\System32\LogFiles\Firewall\pfirewall.log";

    /// <summary>Settings of the machine and of group policies.</summary>
    private static readonly string[] s_keys =
    [
        @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy",
        @"SOFTWARE\Policies\Microsoft\WindowsFirewall",
    ];

    private static readonly string[] s_profiles = ["DomainProfile", "StandardProfile", "PrivateProfile", "PublicProfile"];

    public static IReadOnlyList<string> LogPaths =>
    [
        .. FindSettings("LogFilePath").OfType<string>()
            .Append(DefaultPath)
            .Select(Environment.ExpandEnvironmentVariables)
            .Where(Path.IsPathFullyQualified)
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    public static SourceState FindState() =>
        FindSettings("LogDroppedPackets").Any(value => value is 1) ? SourceState.Working : SourceState.TurnedOff;

    private static IEnumerable<object> FindSettings(string name)
    {
        foreach (var path in s_keys.SelectMany(key => s_profiles.Select(profile => $@"{key}\{profile}\Logging")))
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);

            if (key?.GetValue(name) is { } value)
            {
                yield return value;
            }
        }
    }
}
