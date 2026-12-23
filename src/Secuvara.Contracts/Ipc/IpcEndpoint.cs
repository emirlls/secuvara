namespace Secuvara.Contracts.Ipc;

/// <summary>Where the server listens: a pipe name on Windows, a socket path elsewhere.</summary>
public sealed record IpcEndpoint(string Address)
{
    public const string EnvironmentVariable = "SECUVARA_IPC_ENDPOINT";

    private const string DefaultPipeName = "secuvara-server";
    private const string DefaultSocketPath = "/run/secuvara/server.sock";

    public static IpcEndpoint FromEnvironment()
    {
        var configured = Environment.GetEnvironmentVariable(EnvironmentVariable);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return new IpcEndpoint(configured);
        }

        return new IpcEndpoint(OperatingSystem.IsWindows() ? DefaultPipeName : DefaultSocketPath);
    }
}
