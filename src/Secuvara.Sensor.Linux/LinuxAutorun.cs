using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Linux;

/// <summary>
/// User-level places that start a program at login. Unlike services and cron, these need no root, so
/// a foothold without privileges can still use them to come back.
/// </summary>
internal static class LinuxAutorun
{
    public static FileWatch[] Watches() =>
    [
        new(
            CollectedEventTypes.AutorunAdded,
            Folders: [],
            path => path.EndsWith(".desktop", StringComparison.Ordinal),
            AutostartText.OfDesktop)
        {
            FindFolders = () => Folders(".config/autostart"),
        },
        new(
            CollectedEventTypes.AutorunAdded,
            Folders: [],
            path => path.EndsWith(".service", StringComparison.Ordinal),
            AutostartText.OfUnit)
        {
            FindFolders = () => Folders(".config/systemd/user"),
            IncludesChanges = true,
        },
    ];

    private static IEnumerable<string> Folders(string relative) =>
        LinuxAccounts.FindHomes().Select(home => Path.Combine(home, relative));
}
