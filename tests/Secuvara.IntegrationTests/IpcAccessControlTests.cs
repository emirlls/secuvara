using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Secuvara.Server.Storage;

namespace Secuvara.IntegrationTests;

public sealed class IpcAccessControlTests : IDisposable
{
    private const UnixFileMode OwnerOnly =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly TestEndpoint _test = new();

    public static bool IsWindows => OperatingSystem.IsWindows();

    public static bool IsLinux => OperatingSystem.IsLinux();

    [SupportedOSPlatform("windows")]
    private static HashSet<SecurityIdentifier> ExpectedAccounts =>
    [
        new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
        new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
        WindowsIdentity.GetCurrent().User!,
    ];

    public void Dispose() => _test.Dispose();

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    [SupportedOSPlatform("windows")]
    public async Task Only_the_system_administrators_and_the_service_account_may_open_the_pipe()
    {
        await using var server = await RunningServer.StartAsync(_test);
        await using var pipe = new NamedPipeClientStream(
            ".", _test.Endpoint.Address, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(TestContext.Current.CancellationToken);

        var allowed = pipe.GetAccessControl()
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<PipeAccessRule>()
            .Where(rule => rule.AccessControlType == AccessControlType.Allow)
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .ToHashSet();

        Assert.Equal(
            ExpectedAccounts,
            allowed);
    }

    [Fact(SkipUnless = nameof(IsLinux), Skip = "Linux only")]
    [UnsupportedOSPlatform("windows")]
    public async Task The_socket_directory_is_private_to_the_service_account()
    {
        await using var server = await RunningServer.StartAsync(_test);

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(_test.SocketDirectory));
    }

    [Fact(SkipUnless = nameof(IsLinux), Skip = "Linux only")]
    [UnsupportedOSPlatform("windows")]
    public async Task The_data_directory_is_private_to_the_service_account()
    {
        await using var server = await RunningServer.StartAsync(_test);

        Assert.Equal(OwnerOnly, File.GetUnixFileMode(_test.DataDirectory));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    [SupportedOSPlatform("windows")]
    public async Task Only_the_system_administrators_and_the_service_account_may_read_the_data()
    {
        Directory.CreateDirectory(_test.DataDirectory);
        await using var server = await RunningServer.StartAsync(_test);

        var allowed = new FileInfo(Path.Combine(_test.DataDirectory, "secuvara.db")).GetAccessControl()
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .ToHashSet();

        Assert.Equal(ExpectedAccounts, allowed);
    }

    [Fact(SkipUnless = nameof(IsLinux), Skip = "Linux only")]
    [UnsupportedOSPlatform("windows")]
    public async Task The_server_refuses_a_socket_directory_that_others_can_reach()
    {
        Directory.CreateDirectory(_test.SocketDirectory);
        File.SetUnixFileMode(_test.SocketDirectory, OwnerOnly | UnixFileMode.OtherExecute);

        await Assert.ThrowsAsync<InsecureDirectoryException>(
            () => RunningServer.StartAsync(_test));
    }

    [Fact(SkipUnless = nameof(IsLinux), Skip = "Linux only")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_socket_left_behind_by_a_crash_does_not_block_the_next_start()
    {
        Directory.CreateDirectory(_test.SocketDirectory, OwnerOnly);
        LeaveStaleSocket(_test.Endpoint.Address);
        Assert.True(File.Exists(_test.Endpoint.Address));

        await using var server = await RunningServer.StartAsync(_test);
    }

    // Renaming the bound socket keeps .NET from deleting it on close, as a crash would.
    private static void LeaveStaleSocket(string path)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path + ".tmp"));
        File.Move(path + ".tmp", path);
    }
}
