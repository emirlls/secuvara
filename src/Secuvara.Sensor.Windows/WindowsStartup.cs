namespace Secuvara.Sensor.Windows;

/// <summary>The startup folders, whose contents Windows runs when a user logs in.</summary>
internal static class WindowsStartup
{
    private const string PerUser = @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup";

    public static IReadOnlyList<string> Folders()
    {
        List<string> folders = [Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)];

        var users = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", "Users");
        try
        {
            folders.AddRange(Directory.EnumerateDirectories(users).Select(user => Path.Combine(user, PerUser)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The folder of a single user may be closed; the common one is enough to run.
        }

        return [.. folders.Where(folder => folder.Length > 0)];
    }
}
