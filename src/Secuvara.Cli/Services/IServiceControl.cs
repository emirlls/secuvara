namespace Secuvara.Cli.Services;

/// <summary>The service manager of the operating system.</summary>
internal interface IServiceControl
{
    /// <summary>Returns false for a service that is not installed.</summary>
    bool IsRunning(string service);

    /// <summary>Does nothing if the service is running.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator or root.</exception>
    /// <exception cref="ServiceControlException">The service did not start.</exception>
    void Start(string service);

    /// <summary>Returns when the service has stopped. Does nothing if it is not running.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator or root.</exception>
    /// <exception cref="ServiceControlException">The service did not stop.</exception>
    void Stop(string service);

    /// <summary>Lets a service that may not use the network connect to this server, from its next start on.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator or root.</exception>
    void AllowConnection(string service, string host);

    /// <summary>Undoes <see cref="AllowConnection"/>.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator or root.</exception>
    void DenyConnections(string service);

    /// <summary>Lets a service that may not change anything use the firewall, from its next start on.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator or root.</exception>
    void AllowBlocking(string service);

    /// <summary>Undoes <see cref="AllowBlocking"/>.</summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator or root.</exception>
    void DenyBlocking(string service);
}

internal sealed class ServiceControlException(string service, Exception? innerException = null)
    : Exception($"The service '{service}' did not do what it was told.", innerException)
{
    public string Service { get; } = service;
}
