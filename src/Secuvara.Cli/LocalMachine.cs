using Secuvara.Cli.Resources;
using Secuvara.Cli.Services;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;

namespace Secuvara.Cli;

/// <summary>What the commands use besides the server: the terminal, the services and the data directory.</summary>
/// <param name="ReadSecret">Shows a text and returns what somebody types, without showing it.</param>
/// <param name="ReadLine">Shows a text and returns what somebody types, or null when nobody can.</param>
/// <param name="Services">The services of Secuvara.</param>
/// <param name="DataDirectory">Where the server keeps its data.</param>
/// <param name="ConnectionFile">Exists when this machine is watched by a server elsewhere.</param>
/// <param name="BlockingConsentFile">Exists when the sensor of this machine may block addresses.</param>
/// <param name="StartupFile">What the programs read before they start.</param>
/// <param name="IsInteractive">Whether a person types, who can make mistakes.</param>
/// <param name="LeaveTraces">Leaves harmless traces with this mark for a self-test.</param>
internal sealed record LocalMachine(
    Func<string, string> ReadSecret,
    Func<string, string?> ReadLine,
    IServiceControl Services,
    string DataDirectory,
    string ConnectionFile,
    string BlockingConsentFile,
    string StartupFile,
    bool IsInteractive,
    Func<string, CancellationToken, Task<IReadOnlyList<SelfTestTrace>>> LeaveTraces)
{
    public static LocalMachine Current { get; } = new(
        SecretInput.Read,
        Ask,
        OperatingSystem.IsWindows() ? new WindowsServiceControl() : new SystemdServiceControl(),
        Contracts.DataDirectory.FromEnvironment(),
        ServerConnection.FindPath(),
        BlockingConsent.FindPath(),
        StartupFileLocation.Find(),
        !Console.IsInputRedirected,
        SelfTestTraces.LeaveAsync);

    /// <summary>Reads a new password, twice from a person, because nobody can see a typing error.</summary>
    /// <exception cref="RefusedException">There is no password, or the second one is different.</exception>
    public string ReadNewSecret(string prompt)
    {
        var secret = ReadSecret(prompt);

        if (secret.Length == 0)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.PasswordEmpty);
        }

        return !IsInteractive || ReadSecret(Text.PasswordAgainPrompt) == secret
            ? secret
            : throw new RefusedException(ExitCode.InvalidValue, Text.PasswordsDiffer);
    }

    private static string? Ask(string prompt)
    {
        Console.Error.Write(prompt);
        return Console.ReadLine();
    }
}
