using Secuvara.Server.Storage;

namespace Secuvara.Server.Panel;

/// <summary>
/// Reads <c>secuvara.json</c>. Environment variables such as <c>SECUVARA_PANEL__PORT</c> win over it.
/// </summary>
internal static class StartupFile
{
    private const string EnvironmentPrefix = "SECUVARA_";
    private const string EnvironmentVariable = "SECUVARA_CONFIG";
    private const string DefaultUnixPath = "/etc/secuvara/secuvara.json";

    public static PanelOptions Load()
    {
        var path = Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } configured
            ? Path.GetFullPath(configured)
            : DefaultPath();

        return Load(path);
    }

    internal static PanelOptions Load(string path)
    {
        if (OperatingSystem.IsWindows() && File.Exists(path) && !PrivateDirectory.IsOwnedByTrustedAccount(path))
        {
            throw new InvalidStartupFileException($"'{path}' must belong to an administrator.");
        }

        try
        {
            return new ConfigurationBuilder()
                .AddJsonFile(path, optional: true)
                .AddEnvironmentVariables(EnvironmentPrefix)
                .Build()
                .GetSection("panel")
                .Get<PanelOptions>(options => options.ErrorOnUnknownConfiguration = true) ?? new PanelOptions();
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        {
            throw new InvalidStartupFileException($"'{path}' is not valid. {exception.GetBaseException().Message}", exception);
        }
    }

    private static string DefaultPath() => OperatingSystem.IsWindows()
        ? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Secuvara", "config", "secuvara.json")
        : DefaultUnixPath;
}
