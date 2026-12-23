using System.ComponentModel;
using System.Diagnostics;

namespace Secuvara.Cli.Services;

internal sealed class SystemdServiceControl : IServiceControl
{
    // A full path, so that a manipulated PATH cannot make root run something else.
    private const string Systemctl = "/usr/bin/systemctl";

    public bool IsRunning(string service)
    {
        try
        {
            return Run("is-active", service);
        }
        catch (ServiceControlException)
        {
            return false;
        }
    }

    public void Start(string service) => Change("start", service);

    public void Stop(string service) => Change("stop", service);

    private static void Change(string action, string service)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new UnauthorizedAccessException();
        }

        if (!Run(action, service))
        {
            throw new ServiceControlException(service);
        }
    }

    private static bool Run(string action, string service)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Systemctl, ["--quiet", action, service])
            {
                RedirectStandardError = true,
            })!;

            process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Win32Exception exception)
        {
            throw new ServiceControlException(service, exception);
        }
    }
}
