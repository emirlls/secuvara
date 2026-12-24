using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli;

/// <summary>
/// Leaves harmless traces on this machine and nowhere else. That is why the address is fixed here
/// and cannot be chosen by anybody.
/// </summary>
internal static partial class SelfTestTraces
{
    private const string ThisMachine = "127.0.0.1";
    private const int SshPort = 22;
    private const int LogonNetwork = 3;
    private const int LogonProviderDefault = 0;
    private const int LogonFailure = 1326;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(15);

    /// <param name="mark">What every trace must contain.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    public static async Task<IReadOnlyList<SelfTestTrace>> LeaveAsync(string mark, CancellationToken cancellationToken)
    {
        var login = OperatingSystem.IsWindows() ? Task.FromResult(LogOn(mark)) : LogInWithSshAsync(mark, cancellationToken);
        var website = VisitWebsiteAsync(mark, cancellationToken);

        return
        [
            new SelfTestTrace { Kind = SelfTestKind.Login, State = await login },
            new SelfTestTrace { Kind = SelfTestKind.Website, State = await website },
        ];
    }

    /// <summary>Asks for a page that does not exist, in a way that looks like SQL injection.</summary>
    private static async Task<TraceState> VisitWebsiteAsync(string mark, CancellationToken cancellationToken)
    {
        // A redirect or a proxy could lead to another machine.
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = s_timeout,

#pragma warning disable CA5359 // The certificate is for the name of the website. This is the same machine, and nothing here is secret.
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true },
#pragma warning restore CA5359
        };
        using var client = new HttpClient(handler) { Timeout = s_timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Secuvara-self-test");

        foreach (var scheme in new[] { Uri.UriSchemeHttp, Uri.UriSchemeHttps })
        {
            try
            {
                using var response = await client.GetAsync(
                    new Uri($"{scheme}://{ThisMachine}/{mark}?id=1%27%20UNION%20SELECT%20NULL--"),
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                return TraceState.Left;
            }
            catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConnectionError)
            {
                // Nothing listens there.
            }
            catch (Exception exception) when (exception is HttpRequestException
                || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                return TraceState.Failed;
            }
        }

        return TraceState.NothingToTest;
    }

    /// <summary>Tries one wrong password for an account that does not exist.</summary>
    private static async Task<TraceState> LogInWithSshAsync(string mark, CancellationToken cancellationToken)
    {
        // Without a server, it does not matter whether there is a client.
        if (!await IsListeningAsync(SshPort, cancellationToken))
        {
            return TraceState.NothingToTest;
        }

        using var ssh = new Process
        {
            StartInfo = new ProcessStartInfo("ssh")
            {
                // No configuration of the caller may send this somewhere else.
                ArgumentList =
                {
                    "-F", "none",
                    "-p", $"{SshPort}",
                    "-o", "StrictHostKeyChecking=no",
                    "-o", "UserKnownHostsFile=/dev/null",
                    "-o", "GlobalKnownHostsFile=/dev/null",
                    "-o", "PubkeyAuthentication=no",
                    "-o", "PreferredAuthentications=password,keyboard-interactive",
                    "-o", "NumberOfPasswordPrompts=1",
                    "-o", $"ConnectTimeout={s_timeout.TotalSeconds:0}",
                    "-l", mark,
                    ThisMachine,
                    "exit",
                },
                Environment =
                {
                    // Answers the question for the password with the question, without a terminal.
                    ["SSH_ASKPASS"] = "/bin/echo",
                    ["SSH_ASKPASS_REQUIRE"] = "force",
                    ["LC_ALL"] = "C",
                },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };

        try
        {
            ssh.Start();
        }
        catch (Win32Exception)
        {
            return TraceState.Failed;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_timeout * 2);

        try
        {
            var output = await ssh.StandardError.ReadToEndAsync(timeout.Token);
            await ssh.WaitForExitAsync(timeout.Token);
            return JudgeSsh(output);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            ssh.Kill();
            return TraceState.Failed;
        }
    }

    private static async Task<bool> IsListeningAsync(int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();

        try
        {
            await client.ConnectAsync(ThisMachine, port, cancellationToken);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <param name="output">What the client of OpenSSH says when it was not let in.</param>
    internal static TraceState JudgeSsh(string output)
    {
        // Ends with what the server accepts, such as "Permission denied (publickey,password)."
        var denied = output.LastIndexOf("Permission denied (", StringComparison.Ordinal);

        if (denied < 0)
        {
            return TraceState.Failed;
        }

        // Nobody can guess passwords where none are accepted.
        return output[denied..].Contains("password", StringComparison.Ordinal)
            || output[denied..].Contains("keyboard-interactive", StringComparison.Ordinal)
                ? TraceState.Left
                : TraceState.NothingToTest;
    }

    [SupportedOSPlatform("windows")]
    private static TraceState LogOn(string mark)
    {
        if (LogonUser(mark, ".", mark, LogonNetwork, LogonProviderDefault, out var token))
        {
            CloseHandle(token);
            return TraceState.Failed;
        }

        return Marshal.GetLastPInvokeError() == LogonFailure ? TraceState.Left : TraceState.Failed;
    }

    [SupportedOSPlatform("windows")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("advapi32.dll", EntryPoint = "LogonUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LogonUser(
        string user, string domain, string password, int type, int provider, out nint token);

    [SupportedOSPlatform("windows")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
