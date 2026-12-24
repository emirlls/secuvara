namespace Secuvara.Contracts.Startup;

/// <summary>Finds <c>secuvara.json</c>, in which every program has a section of its own.</summary>
public static class StartupFileLocation
{
    /// <summary>Environment variables such as <c>SECUVARA_PANEL__PORT</c> win over the file.</summary>
    public const string EnvironmentPrefix = "SECUVARA_";

    private const string EnvironmentVariable = "SECUVARA_CONFIG";
    private const string DefaultUnixPath = "/etc/secuvara/secuvara.json";

    public static string Find() => Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } configured
        ? Path.GetFullPath(configured)
        : DefaultPath();

    /// <summary>
    /// Whether nobody but an administrator can have created the file or directory. By default, every Windows
    /// user may create directories where it is expected.
    /// </summary>
    public static bool IsTrusted(string path) =>
        !OperatingSystem.IsWindows() || !Path.Exists(path) || TrustedAccounts.IsOwnerOf(path);

    private static string DefaultPath() => OperatingSystem.IsWindows()
        ? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Secuvara", "config", "secuvara.json")
        : DefaultUnixPath;
}
