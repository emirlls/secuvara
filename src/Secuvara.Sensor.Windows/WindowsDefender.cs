using System.Management;
using System.Runtime.InteropServices;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Windows;

/// <summary>Asks Microsoft Defender whether its real-time protection is on.</summary>
internal static class WindowsDefender
{
    // Next to another antivirus, Defender is passive or does not run. Then, it is not its job.
    private const string InCharge = "Normal";

    // What Defender answers when its service does not run: RPC_S_SERVER_UNAVAILABLE.
    private const int ServiceStopped = unchecked((int)0x800106BA);

    /// <exception cref="LogSourceException">Windows does not tell.</exception>
    public static ProtectionState FindProtection()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                new ManagementScope(@"root\Microsoft\Windows\Defender"),
                new ObjectQuery("SELECT AMRunningMode, RealTimeProtectionEnabled FROM MSFT_MpComputerStatus"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(30) });
            using var results = searcher.Get();

            foreach (var status in results)
            {
                using (status)
                {
                    return Judge(status["AMRunningMode"] as string, status["RealTimeProtectionEnabled"] as bool?);
                }
            }

            return ProtectionState.NotInCharge;
        }
        catch (ManagementException exception) when (
            exception.ErrorCode is ManagementStatus.InvalidNamespace or ManagementStatus.InvalidClass
            || (int)exception.ErrorCode == ServiceStopped)
        {
            return ProtectionState.NotInCharge;
        }
        catch (Exception exception) when (exception is ManagementException or COMException or UnauthorizedAccessException)
        {
            throw new LogSourceException(
                exception is UnauthorizedAccessException or ManagementException { ErrorCode: ManagementStatus.AccessDenied }
                    ? SourceState.PermissionDenied
                    : SourceState.Failed,
                "Microsoft Defender does not tell whether it protects this machine.",
                exception);
        }
    }

    internal static ProtectionState Judge(string? mode, bool? isOn) => mode != InCharge
        ? ProtectionState.NotInCharge
        : isOn == false ? ProtectionState.Off : ProtectionState.On;
}
