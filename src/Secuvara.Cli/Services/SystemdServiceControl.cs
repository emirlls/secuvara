using System.ComponentModel;
using System.Diagnostics;
using System.Net;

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

    public void AllowConnection(string service, string host)
    {
        var path = FindDropIn(service);

        // Whoever writes a name has to look it up somewhere, which can be anywhere.
        var allowed = IPAddress.TryParse(host, out var address) ? address.ToString() : "any";

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"[Service]\nIPAddressAllow={allowed}\nRestrictAddressFamilies=AF_INET AF_INET6\n");
        Reload(service);
    }

    public void DenyConnections(string service)
    {
        var path = FindDropIn(service);

        if (File.Exists(path))
        {
            File.Delete(path);
            Reload(service);
        }
    }

    private static string FindDropIn(string service) => $"/etc/systemd/system/{service}.service.d/secuvara-join.conf";

    private static void Reload(string service)
    {
        if (!Run("daemon-reload"))
        {
            throw new ServiceControlException(service);
        }
    }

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

    private static bool Run(string action, params string[] services)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Systemctl, ["--quiet", action, .. services])
            {
                RedirectStandardError = true,
            })!;

            process.StandardError.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Win32Exception exception)
        {
            throw new ServiceControlException(services.FirstOrDefault() ?? action, exception);
        }
    }
}
