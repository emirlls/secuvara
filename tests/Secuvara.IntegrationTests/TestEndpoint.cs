using Secuvara.Contracts.Ipc;

namespace Secuvara.IntegrationTests;

/// <summary>A unique IPC endpoint and data directory, so tests can run in parallel and next to an installed Secuvara.</summary>
internal sealed class TestEndpoint : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"scv-{Guid.NewGuid():N}"[..16]);

    public TestEndpoint() =>
        Endpoint = new IpcEndpoint(
            OperatingSystem.IsWindows() ? $"secuvara-test-{Guid.NewGuid():N}" : Path.Combine(_directory, "server.sock"));

    public IpcEndpoint Endpoint { get; }

    public string SocketDirectory => _directory;

    public string DataDirectory => _directory + "-data";

    public void Dispose()
    {
        foreach (var directory in new[] { SocketDirectory, DataDirectory }.Where(Directory.Exists))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
