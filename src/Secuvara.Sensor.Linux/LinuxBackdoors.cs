using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Linux;

/// <summary>Existing files to which one line is added to come back, or to stay unseen.</summary>
internal static class LinuxBackdoors
{
    private static readonly string[] s_shellFiles =
    [
        ".bashrc", ".bash_profile", ".bash_login", ".bash_logout", ".profile", ".zshrc", ".zshenv", ".zprofile", ".zlogin",
    ];

    private static readonly string[] s_systemShellFiles =
    [
        "/etc/profile", "/etc/bash.bashrc", "/etc/bashrc", "/etc/zshenv", "/etc/zshrc", "/etc/zsh/zshenv",
        "/etc/zsh/zshrc", "/etc/zsh/zprofile",
    ];

    /// <summary>Keys that may log in without a password.</summary>
    public static LineWatch Keys { get; } = new(
        CollectedEventTypes.SshKeyAdded,
        () => InHomes(".ssh/authorized_keys", ".ssh/authorized_keys2"),
        BackdoorText.OfAuthorizedKeys);

    public static LineWatch[] Startup { get; } =
    [
        new(
            CollectedEventTypes.AutorunAdded,
            () => [.. s_systemShellFiles, .. FindProfiles(), .. InHomes(s_shellFiles)],
            BackdoorText.OfShell),
        new(
            CollectedEventTypes.AutorunAdded,
            () => ["/etc/rc.local", "/etc/rc.d/rc.local", "/etc/ssh/sshrc"],
            BackdoorText.OfScript),
        new(CollectedEventTypes.AutorunAdded, () => InHomes(".ssh/rc"), BackdoorText.OfForeignScript),
        new(CollectedEventTypes.LibraryPreloaded, () => ["/etc/ld.so.preload"], BackdoorText.OfScript),
    ];

    private static IEnumerable<string> InHomes(params string[] files) =>
        LinuxAccounts.FindHomes().SelectMany(home => files.Select(file => Path.Combine(home, file)));

    private static string[] FindProfiles()
    {
        try
        {
            return Directory.GetFiles("/etc/profile.d");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
