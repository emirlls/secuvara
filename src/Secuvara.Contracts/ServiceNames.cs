namespace Secuvara.Contracts;

/// <summary>What the installed services are called.</summary>
public static class ServiceNames
{
    public const string WindowsServer = "SecuvaraServer";
    public const string WindowsSensor = "SecuvaraSensor";

    public static string Server => OperatingSystem.IsWindows() ? WindowsServer : "secuvara-server";

    public static string Sensor => OperatingSystem.IsWindows() ? WindowsSensor : "secuvara-sensor";
}
