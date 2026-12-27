using System.Diagnostics.Eventing.Reader;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Windows;

/// <summary>Finds out whether Sysmon is installed. It is a tool that administrators add to Windows.</summary>
internal static class WindowsSysmon
{
    public const string Log = "Microsoft-Windows-Sysmon/Operational";

    public static SourceState FindState() => FindState(Log);

    internal static SourceState FindState(string log)
    {
        try
        {
            using var configuration = new EventLogConfiguration(log);
            return configuration.IsEnabled ? SourceState.Working : SourceState.TurnedOff;
        }
        catch (EventLogNotFoundException)
        {
            return SourceState.NotConfigured;
        }
        catch (UnauthorizedAccessException)
        {
            // It is there. Reading it says what is missing.
            return SourceState.Working;
        }
    }
}
