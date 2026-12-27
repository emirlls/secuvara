using Microsoft.Extensions.Configuration;

namespace Secuvara.Contracts.Startup;

/// <summary>Reads what the programs need to know before they can start.</summary>
public static class StartupFile
{
    private const string Panel = "panel";
    private const string Sensors = "sensors";
    private const string Sensor = "sensor";
    private const string Devices = "devices";

    /// <exception cref="InvalidStartupFileException">The file contains a mistake.</exception>
    public static StartupOptions Load() => Load(StartupFileLocation.Find());

    /// <inheritdoc cref="Load()"/>
    public static StartupOptions Load(string path) => Read(
        path,
        file => new StartupOptions(
            Get<PanelOptions>(file, Panel),
            Get<SensorListenerOptions>(file, Sensors),
            Get<DeviceListenerOptions>(file, Devices)));

    /// <summary>Reads the section of the sensor, which the other programs do not need.</summary>
    /// <inheritdoc cref="Load()"/>
    public static SensorOptions LoadSensor() => LoadSensor(StartupFileLocation.Find());

    /// <inheritdoc cref="LoadSensor()"/>
    public static SensorOptions LoadSensor(string path)
    {
        var options = Read(path, file => Get<SensorOptions>(file, Sensor));

        return options.FindInvalidPath() is { } invalid
            ? throw new InvalidStartupFileException($"'{invalid}' is not a full path.")
            : options;
    }

    /// <summary>Finds every mistake that would keep one of the programs from starting, and sections that nobody reads.</summary>
    /// <inheritdoc cref="Load()"/>
    public static void Validate(string path)
    {
        var options = Load(path);
        options.Panel.GetAddress();
        options.Sensors.GetAddress();
        options.Devices.Read();
        LoadSensor(path);

        if (options.Panel.UsesHttps)
        {
            options.Panel.LoadCertificate().Dispose();
        }

        if (File.Exists(path) && FindUnknownSection(path) is { } unknown)
        {
            throw new InvalidStartupFileException($"'{path}' is not valid. There is no section '{unknown}'.");
        }
    }

    private static T Read<T>(string path, Func<IConfigurationRoot, T> read)
    {
        if (!StartupFileLocation.IsTrusted(path))
        {
            throw new InvalidStartupFileException($"'{path}' must belong to an administrator.");
        }

        try
        {
            return read(new ConfigurationBuilder()
                .AddJsonFile(path, optional: true)
                .AddEnvironmentVariables(StartupFileLocation.EnvironmentPrefix)
                .Build());
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        {
            throw new InvalidStartupFileException($"'{path}' is not valid. {exception.GetBaseException().Message}", exception);
        }
    }

    private static T Get<T>(IConfigurationRoot file, string section) where T : new() =>
        file.GetSection(section).Get<T>(options => options.ErrorOnUnknownConfiguration = true) ?? new T();

    private static string? FindUnknownSection(string path)
    {
        var known = new[] { Panel, Sensors, Sensor, Devices };
        var file = new ConfigurationBuilder().AddJsonFile(path).Build();

        return file.GetChildren().Select(section => section.Key)
            .FirstOrDefault(key => !known.Contains(key, StringComparer.OrdinalIgnoreCase));
    }
}

/// <param name="Panel">Where the web panel listens.</param>
/// <param name="Sensors">Where sensors on other machines connect.</param>
/// <param name="Devices">Where routers and firewalls send their messages.</param>
public sealed record StartupOptions(PanelOptions Panel, SensorListenerOptions Sensors, DeviceListenerOptions Devices);
