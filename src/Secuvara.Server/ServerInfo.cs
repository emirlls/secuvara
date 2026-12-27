using System.Reflection;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server;

internal sealed class ServerInfo(TimeProvider timeProvider)
{
    public string Version { get; } =
        typeof(ServerInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    public SoftwareVersion ParseVersion() => SoftwareVersion.TryParse(Version, out var version)
        ? version
        : throw new InvalidOperationException($"'{Version}' is not a version.");

    public DateTimeOffset StartedAtUtc { get; } = timeProvider.GetUtcNow();
}
