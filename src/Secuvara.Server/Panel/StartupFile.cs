using Secuvara.Contracts;
using Secuvara.Server.Sensors;

namespace Secuvara.Server.Panel;

/// <summary>Reads what the server needs to know before it can start.</summary>
internal static class StartupFile
{
    public static StartupOptions Load() => Load(StartupFileLocation.Find());

    internal static StartupOptions Load(string path)
    {
        if (!StartupFileLocation.IsTrusted(path))
        {
            throw new InvalidStartupFileException($"'{path}' must belong to an administrator.");
        }

        try
        {
            var file = new ConfigurationBuilder()
                .AddJsonFile(path, optional: true)
                .AddEnvironmentVariables(StartupFileLocation.EnvironmentPrefix)
                .Build();

            return new StartupOptions(
                Read<PanelOptions>(file, "panel"), Read<SensorListenerOptions>(file, "sensors"));
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        {
            throw new InvalidStartupFileException($"'{path}' is not valid. {exception.GetBaseException().Message}", exception);
        }
    }

    private static T Read<T>(IConfigurationRoot file, string section) where T : new() =>
        file.GetSection(section).Get<T>(options => options.ErrorOnUnknownConfiguration = true) ?? new T();
}

/// <param name="Panel">Where the web panel listens.</param>
/// <param name="Sensors">Where sensors on other machines connect.</param>
internal sealed record StartupOptions(PanelOptions Panel, SensorListenerOptions Sensors);
