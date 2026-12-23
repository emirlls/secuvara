using System.Text.Json.Serialization;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>The machine-readable status. Raise <see cref="CurrentSchemaVersion"/> on breaking changes.</summary>
internal sealed record StatusReport(StatusReport.ServerPart Server, StatusReport.SensorPart Sensor)
{
    private const int CurrentSchemaVersion = 1;

    public static StatusReport Unreachable { get; } =
        new(new ServerPart("unreachable", null, null), new SensorPart("unknown", null, null, null));

    [JsonPropertyOrder(-1)]
    public int SchemaVersion { get; } = CurrentSchemaVersion;

    public static StatusReport From(GetStatusReply status) => new(
        new ServerPart("running", status.Server.Version, status.Server.StartedAt.ToDateTimeOffset()),
        new SensorPart(
            status.Sensor.Connection switch
            {
                SensorConnection.NeverConnected => "neverConnected",
                SensorConnection.Connected => "connected",
                SensorConnection.Lost => "lost",
                _ => "unknown",
            },
            status.Sensor.HasVersion ? status.Sensor.Version : null,
            status.Sensor.LastSeenAt?.ToDateTimeOffset(),
            status.Sensor.Sources.Select(source => new SourcePart(source.Name, Json.Name(source.State)))));

    public string ToJson() => Json.Write(this);

    internal sealed record ServerPart(string State, string? Version, DateTimeOffset? StartedAtUtc);

    internal sealed record SensorPart(
        string State, string? Version, DateTimeOffset? LastSeenAtUtc, IEnumerable<SourcePart>? Sources);

    internal sealed record SourcePart(string Name, string State);
}
