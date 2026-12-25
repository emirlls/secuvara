using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Linux;

internal sealed partial class LinuxFileFacts : IFileFacts
{
    private const int CurrentDirectory = -100;
    private const int DoNotFollowLinks = 0x100;
    private const int OpenWithoutWaiting = 0x800;
    private const int CloseOnExecute = 0x80000;
    private const int NoEntry = 2;
    private const int NoAccess = 13;
    private const uint OwnerAndChangeTime = 0x8 | 0x80;

    /// <summary>
    /// The time of the last change of the file or its name. Unlike the other times it cannot be
    /// set to a value of choice.
    /// </summary>
    public FileFacts Read(string path)
    {
        if (GetStatus(CurrentDirectory, path, DoNotFollowLinks, OwnerAndChangeTime, out var status) != 0)
        {
            throw new IOException($"'{path}' cannot be examined: {Marshal.GetLastPInvokeErrorMessage()}");
        }

        return new FileFacts(
            DateTimeOffset.FromUnixTimeSeconds(status.ChangedSeconds).AddTicks(status.ChangedNanoseconds / 100),
            LinuxAccounts.FindName(status.UserId.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Does not wait for somebody to write when it is a pipe. Otherwise any user could stop the sensor
    /// with one in place of an expected file.
    /// </summary>
    public Stream Open(string path)
    {
        var handle = Open(path, OpenWithoutWaiting | CloseOnExecute);

        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw error switch
            {
                NoEntry => new FileNotFoundException($"'{path}' does not exist."),
                NoAccess => new UnauthorizedAccessException($"No permission to read '{path}'."),
                _ => new IOException($"'{path}' cannot be read: {Marshal.GetPInvokeErrorMessage(error)}"),
            };
        }

        return new FileStream(handle, FileAccess.Read);
    }

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial SafeFileHandle Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int GetStatus(int directory, string path, int flags, uint mask, out Status status);

    // struct statx, which is the same on every processor
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Status
    {
        [FieldOffset(20)]
        public uint UserId;

        [FieldOffset(96)]
        public long ChangedSeconds;

        [FieldOffset(104)]
        public uint ChangedNanoseconds;
    }
}
