using System.ComponentModel;
using System.Runtime.InteropServices;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Windows;

/// <summary>Finds out whether Windows logs which programs are started. It does not unless somebody turns it on.</summary>
internal static partial class AuditPolicy
{
    private const uint Success = 1;
    private const int AccessDenied = 5;
    private const int PrivilegeNotHeld = 1314;
    private const uint SecurityPrivilege = 8;

    private static readonly Guid s_processCreation = new("0cce922b-69ae-11d9-bed3-505054503030");

    /// <exception cref="LogSourceException">Windows does not tell.</exception>
    public static unsafe SourceState FindProcessCreation()
    {
        // Services have this right, but it has to be turned on before it counts. Without it, Windows
        // may still answer, so whether this worked shows below.
        _ = AdjustPrivilege(SecurityPrivilege, enable: true, currentThread: false, out _);

        var category = s_processCreation;

        if (!QueryPolicy(&category, 1, out var policy))
        {
            var error = Marshal.GetLastPInvokeError();
            throw new LogSourceException(
                error is AccessDenied or PrivilegeNotHeld ? SourceState.PermissionDenied : SourceState.Failed,
                "Windows does not tell whether it logs the start of programs.",
                new Win32Exception(error));
        }

        try
        {
            return (policy->Setting & Success) != 0 ? SourceState.Working : SourceState.TurnedOff;
        }
        finally
        {
            Free(policy);
        }
    }

    [LibraryImport("advapi32.dll", EntryPoint = "AuditQuerySystemPolicy", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static unsafe partial bool QueryPolicy(Guid* categories, uint count, out Policy* policy);

    [LibraryImport("advapi32.dll", EntryPoint = "AuditFree")]
    private static unsafe partial void Free(void* buffer);

    [LibraryImport("ntdll.dll", EntryPoint = "RtlAdjustPrivilege")]
    private static partial int AdjustPrivilege(
        uint privilege,
        [MarshalAs(UnmanagedType.U1)] bool enable,
        [MarshalAs(UnmanagedType.U1)] bool currentThread,
        [MarshalAs(UnmanagedType.U1)] out bool wasEnabled);

    [StructLayout(LayoutKind.Sequential)]
    private struct Policy
    {
        public Guid Subcategory;
        public uint Setting;
        public Guid Category;
    }
}
