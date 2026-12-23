namespace Secuvara.Server.Storage;

/// <summary>Where the server keeps its database.</summary>
internal static class DataDirectory
{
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
