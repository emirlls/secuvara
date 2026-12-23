namespace Secuvara.Contracts;

/// <summary>Where the server keeps its database, and how the command line hands it a backup.</summary>
public static class DataDirectory
{
    /// <summary>A backup that the server puts in place of its database the next time it starts.</summary>
    public const string PendingRestore = "restore.db";

    /// <summary>What the server renames a pending backup to when it cannot use it.</summary>
    public const string RefusedRestore = "restore.refused";

    private const string EnvironmentVariable = "SECUVARA_DATA_DIRECTORY";
    private const string DefaultUnixPath = "/var/lib/secuvara";

    public static string FromEnvironment()
    {
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        return OperatingSystem.IsWindows()
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Secuvara", "data")
            : DefaultUnixPath;
    }
}
