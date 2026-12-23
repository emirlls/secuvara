using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Linux;

/// <summary>Where Linux finds what it has to start by itself.</summary>
internal static class LinuxAutostart
{
    // Packages use another folder, so an installation is not an alert.
    private static readonly FileWatch s_services = new(
        CollectedEventTypes.ServiceAdded,
        ["/etc/systemd/system"],
        path => path.EndsWith(".service", StringComparison.Ordinal) && IsWrittenByPeople(path),
        AutostartText.OfUnit)
    {
        IncludesChanges = true,
    };

    private static readonly FileWatch s_timers = new(
        CollectedEventTypes.TaskAdded,
        ["/etc/systemd/system"],
        path => path.EndsWith(".timer", StringComparison.Ordinal) && IsWrittenByPeople(path),
        Describe: null)
    {
        IncludesChanges = true,
    };

    private static readonly FileWatch s_jobs = new(
        CollectedEventTypes.TaskAdded,
        ["/etc/cron.d", "/etc/cron.hourly", "/etc/cron.daily", "/etc/cron.weekly", "/etc/cron.monthly", "/var/spool/cron"],
        path => !IsTemporary(Path.GetFileName(path)),
        AutostartText.OfCron)
    {
        IncludesChanges = true,
    };

    public static FileWatch[] Watches { get; } = [s_services, s_timers, s_jobs];

    // Every update of a snap writes its services again.
    private static bool IsWrittenByPeople(string path) =>
        !Path.GetFileName(path).StartsWith("snap.", StringComparison.Ordinal);

    // Editors, crontab and package managers write a copy first. Cron ignores names with a dot.
    private static bool IsTemporary(string name) =>
        name.Contains('.', StringComparison.Ordinal) || name.EndsWith('~') || name.StartsWith('#');
}
