using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace Secuvara.Domain.Sensors;

/// <summary>
/// A version reported by another process. Only characters used by semantic versions are accepted,
/// so the value is safe to show in a terminal, a page or a log.
/// </summary>
public sealed record SoftwareVersion
{
    public const int MaxLength = 64;

    private static readonly SearchValues<char> s_allowedCharacters =
        SearchValues.Create("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz.-+");

    private readonly string _value;

    private SoftwareVersion(string value) => _value = value;

    public static bool TryParse(string? value, [NotNullWhen(true)] out SoftwareVersion? version)
    {
        var isValid = value is { Length: > 0 and <= MaxLength }
            && !value.AsSpan().ContainsAnyExcept(s_allowedCharacters);

        version = isValid ? new SoftwareVersion(value!) : null;
        return isValid;
    }

    public override string ToString() => _value;
}
