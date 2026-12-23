using Secuvara.Cli.Services;

namespace Secuvara.Cli;

/// <summary>What the commands use besides the server: the terminal, the services and the data directory.</summary>
/// <param name="ReadSecret">Shows a text and returns what somebody types, without showing it.</param>
/// <param name="ReadLine">Shows a text and returns what somebody types, or null when nobody can.</param>
internal sealed record LocalMachine(
    Func<string, string> ReadSecret, Func<string, string?> ReadLine, IServiceControl Services, string DataDirectory)
{
    public static LocalMachine Current { get; } = new(
        SecretInput.Read,
        Ask,
        OperatingSystem.IsWindows() ? new WindowsServiceControl() : new SystemdServiceControl(),
        Contracts.DataDirectory.FromEnvironment());

    private static string? Ask(string prompt)
    {
        Console.Error.Write(prompt);
        return Console.ReadLine();
    }
}
