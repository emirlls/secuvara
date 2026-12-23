using Secuvara.Contracts;

namespace Secuvara.Server.Panel;

/// <summary>Reads what the panel needs to know before it can start.</summary>
internal static class StartupFile
{
    public static PanelOptions Load() => Load(StartupFileLocation.Find());

    internal static PanelOptions Load(string path)
    {
        if (!StartupFileLocation.IsTrusted(path))
        {
            throw new InvalidStartupFileException($"'{path}' must belong to an administrator.");
        }

        try
        {
            return new ConfigurationBuilder()
                .AddJsonFile(path, optional: true)
                .AddEnvironmentVariables(StartupFileLocation.EnvironmentPrefix)
                .Build()
                .GetSection("panel")
                .Get<PanelOptions>(options => options.ErrorOnUnknownConfiguration = true) ?? new PanelOptions();
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        {
            throw new InvalidStartupFileException($"'{path}' is not valid. {exception.GetBaseException().Message}", exception);
        }
    }
}
