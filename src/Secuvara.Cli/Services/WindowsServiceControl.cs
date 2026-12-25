using System.ComponentModel;
using System.Runtime.Versioning;
using System.ServiceProcess;

namespace Secuvara.Cli.Services;

[SupportedOSPlatform("windows")]
internal sealed class WindowsServiceControl : IServiceControl
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(1);

    public bool IsRunning(string service)
    {
        using var controller = new ServiceController(service);

        try
        {
            return controller.Status == ServiceControllerStatus.Running;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public void Start(string service) =>
        Change(service, ServiceControllerStatus.Running, controller => controller.Start());

    public void Stop(string service) =>
        Change(service, ServiceControllerStatus.Stopped, controller => controller.Stop());

    // Windows has no such limits for a service.
    public void AllowConnection(string service, string host)
    {
    }

    public void DenyConnections(string service)
    {
    }

    public void AllowBlocking(string service)
    {
    }

    public void DenyBlocking(string service)
    {
    }

    private static void Change(string service, ServiceControllerStatus wanted, Action<ServiceController> change)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new UnauthorizedAccessException();
        }

        using var controller = new ServiceController(service);

        try
        {
            if (controller.Status != wanted)
            {
                change(controller);
                controller.WaitForStatus(wanted, s_timeout);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception
            or System.ServiceProcess.TimeoutException)
        {
            throw new ServiceControlException(service, exception);
        }
    }
}
