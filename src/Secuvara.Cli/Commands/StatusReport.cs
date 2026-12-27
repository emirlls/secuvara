using System.Text.Json.Serialization;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>The machine-readable status. Raise <see cref="CurrentSchemaVersion"/> on breaking changes.</summary>
internal sealed record StatusReport(
    StatusReport.ServerPart Server,
    StatusReport.SensorPart Sensor,
    IEnumerable<StatusReport.JoinedPart>? Joined = null,
    StatusReport.StoragePart? Storage = null,
    IEnumerable<StatusReport.DevicePart>? Devices = null)
{
    private const int CurrentSchemaVersion = 1;

    public static StatusReport Unreachable { get; } =
        new(new ServerPart("unreachable", null, null), new SensorPart("unknown", null, null, null));

    [JsonPropertyOrder(-1)]
    public int SchemaVersion { get; } = CurrentSchemaVersion;

    public static StatusReport From(GetStatusReply status) => new(
        new ServerPart(
            "running",
            status.Server.Version,
            status.Server.StartedAt.ToDateTimeOffset(),
            NewerVersion: status.Server.HasNewerVersion ? status.Server.NewerVersion : null),
        ToPart(status.Sensor),
        status.Joined.Select(joined => new JoinedPart(joined.Name, ToPart(joined.Status))),
        new StoragePart(status.Storage.UsedBytes, status.Storage.LimitBytes),
        status.Devices.Select(device => new DevicePart(
            device.Name, device.Address, device.IsListening, device.LastMessageAt?.ToDateTimeOffset())));

    /// <summary>Describes a machine that is watched by a server elsewhere.</summary>
    public static string ToJson(string server, bool isAccepted, bool isRunning) => new StatusReport(
        new ServerPart(isAccepted ? "elsewhere" : "unreachable", null, null, server),
        new SensorPart(isRunning ? "running" : "stopped", null, null, null)).ToJson();

    public static SensorPart ToPart(SensorStatus sensor) => new(
        sensor.Connection switch
        {
            SensorConnection.NeverConnected => "neverConnected",
            SensorConnection.Connected => "connected",
            SensorConnection.Lost => "lost",
            _ => "unknown",
        },
        sensor.HasVersion ? sensor.Version : null,
        sensor.LastSeenAt?.ToDateTimeOffset(),
        sensor.Sources.Select(source => new SourcePart(source.Name, Json.Name(source.State))),
        sensor.ClockDifference is { } difference ? (int)difference.ToTimeSpan().TotalSeconds : null);

    public string ToJson() => Json.Write(this);

    internal sealed record ServerPart(string State, string? Version, DateTimeOffset? StartedAtUtc, string? Address = null, string? NewerVersion = null);

    internal sealed record SensorPart(
        string State,
        string? Version,
        DateTimeOffset? LastSeenAtUtc,
        IEnumerable<SourcePart>? Sources,
        int? ClockDifferenceSeconds = null);

    internal sealed record JoinedPart(string Name, SensorPart Sensor);

    internal sealed record StoragePart(long UsedBytes, long LimitBytes);

    internal sealed record DevicePart(
        string Name, string Address, bool CanArrive, DateTimeOffset? LastMessageAtUtc);

    internal sealed record SourcePart(string Name, string State);
}
