using Secuvara.Cli.Services;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;

namespace Secuvara.Cli;

/// <summary>What the commands use besides the server: the terminal, the services and the data directory.</summary>
/// <param name="ReadSecret">Shows a text and returns what somebody types, without showing it.</param>
/// <param name="ReadLine">Shows a text and returns what somebody types, or null when nobody can.</param>
/// <param name="Services">The services of Secuvara.</param>
/// <param name="DataDirectory">Where the server keeps its data.</param>
/// <param name="ConnectionFile">Exists when this machine is watched by a server elsewhere.</param>
/// <param name="LeaveTraces">Leaves harmless traces with this mark for a self-test.</param>
internal sealed record LocalMachine(
    Func<string, string> ReadSecret,
    Func<string, string?> ReadLine,
    IServiceControl Services,
    string DataDirectory,
    string ConnectionFile,
    Func<string, CancellationToken, Task<IReadOnlyList<SelfTestTrace>>> LeaveTraces)
{
    public static LocalMachine Current { get; } = new(
        SecretInput.Read,
        Ask,
        OperatingSystem.IsWindows() ? new WindowsServiceControl() : new SystemdServiceControl(),
        Contracts.DataDirectory.FromEnvironment(),
        ServerConnection.FindPath(),
        SelfTestTraces.LeaveAsync);

    private static string? Ask(string prompt)
    {
        Console.Error.Write(prompt);
        return Console.ReadLine();
    }
}
