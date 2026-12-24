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
            [.. Folders(".config/autostart")],
            path => path.EndsWith(".desktop", StringComparison.Ordinal),
            AutostartText.OfDesktop),
        new(
            CollectedEventTypes.AutorunAdded,
            [.. Folders(".config/systemd/user")],
            path => path.EndsWith(".service", StringComparison.Ordinal),
            AutostartText.OfUnit)
        {
            IncludesChanges = true,
        },
    ];

    private static IEnumerable<string> Folders(string relative) =>
        Homes().Select(home => Path.Combine(home, relative));

    private static List<string> Homes()
    {
        List<string> homes = ["/root"];
        try
        {
            homes.AddRange(Directory.GetDirectories("/home"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Without access to the home folders the root entry is still watched.
        }

        return homes;
    }
}
