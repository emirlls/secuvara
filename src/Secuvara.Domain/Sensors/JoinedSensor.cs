using System.Text.RegularExpressions;

namespace Secuvara.Domain.Sensors;

/// <summary>A sensor on another machine that may report to this server.</summary>
public sealed partial record JoinedSensor
{
    /// <summary>Stands for the sensor on the machine of the server, which never has to join.</summary>
    public const long LocalId = 0;

    /// <summary>Never given out twice.</summary>
    public long Id { get; init; }

    /// <summary>
    /// The name of its machine everywhere in Secuvara. A person chose it, because a machine in the
    /// wrong hands could claim to be another one.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>Identifies the certificate that only this sensor has the key for.</summary>
    public required string Fingerprint { get; init; }

    public required DateTimeOffset JoinedAtUtc { get; init; }

    public static bool IsValidName(string name) => NamePattern().IsMatch(name);

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,62}\z")]
    private static partial Regex NamePattern();
}
