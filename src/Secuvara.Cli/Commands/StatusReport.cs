using System.Text.Json;
using System.Text.Json.Serialization;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>The machine-readable status. Raise <see cref="CurrentSchemaVersion"/> on breaking changes.</summary>
internal sealed record StatusReport(StatusReport.ServerPart Server, StatusReport.SensorPart Sensor)
{
    private const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static StatusReport Unreachable { get; } =
        new(new ServerPart("unreachable", null, null), new SensorPart("unknown", null, null));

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
            status.Sensor.LastSeenAt?.ToDateTimeOffset()));

    public string ToJson() => JsonSerializer.Serialize(this, s_options);

    internal sealed record ServerPart(string State, string? Version, DateTimeOffset? StartedAtUtc);

    internal sealed record SensorPart(string State, string? Version, DateTimeOffset? LastSeenAtUtc);
}
