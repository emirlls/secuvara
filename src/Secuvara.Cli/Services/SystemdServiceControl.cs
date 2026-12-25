using System.ComponentModel;
using System.Diagnostics;
using System.Net;

namespace Secuvara.Cli.Services;

internal sealed class SystemdServiceControl : IServiceControl
{
    // A full path, so that a manipulated PATH cannot make root run something else.
    private const string Systemctl = "/usr/bin/systemctl";

    // The package removes both when it is purged.
    private const string JoinDropIn = "secuvara-join.conf";
    private const string BlockDropIn = "secuvara-block.conf";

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
        // Whoever writes a name has to look it up somewhere, which can be anywhere.
        var allowed = IPAddress.TryParse(host, out var address) ? address.ToString() : "any";

        AddDropIn(service, JoinDropIn, $"IPAddressAllow={allowed}\nRestrictAddressFamilies=AF_INET AF_INET6\n");
    }

    public void DenyConnections(string service) => RemoveDropIn(service, JoinDropIn);

    public void AllowBlocking(string service) =>
        AddDropIn(service, BlockDropIn, "CapabilityBoundingSet=CAP_NET_ADMIN\n");

    public void DenyBlocking(string service) => RemoveDropIn(service, BlockDropIn);

    private static void AddDropIn(string service, string name, string limits)
    {
        var path = FindDropIn(service, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"[Service]\n{limits}");
        Reload(service);
    }

    private static void RemoveDropIn(string service, string name)
    {
        var path = FindDropIn(service, name);

        if (File.Exists(path))
        {
            File.Delete(path);
            Reload(service);
        }
    }

    private static string FindDropIn(string service, string name) => $"/etc/systemd/system/{service}.service.d/{name}";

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
