using System.Reflection;

namespace Secuvara.Server;

internal sealed class ServerInfo(TimeProvider timeProvider)
{
    public string Version { get; } =
        typeof(ServerInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    public DateTimeOffset StartedAtUtc { get; } = timeProvider.GetUtcNow();
}
