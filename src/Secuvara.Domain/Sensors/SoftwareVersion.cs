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

    /// <summary>
    /// Whether this version was published after the other one. A preview, such as 1.0.0-rc.1, comes
    /// before the version it leads to. What cannot be compared is not newer.
    /// </summary>
    public bool IsNewerThan(SoftwareVersion other)
    {
        if (Parse(_value) is not var (mine, isMinePreview) || Parse(other._value) is not var (theirs, isTheirsPreview))
        {
            return false;
        }

        return mine > theirs || (mine == theirs && !isMinePreview && isTheirsPreview);
    }

    public override string ToString() => _value;

    private static (Version Numbers, bool IsPreview)? Parse(string value)
    {
        var release = value.Split('+')[0];
        var numbers = release.Split('-')[0];

        return numbers.Count(c => c == '.') == 2 && Version.TryParse(numbers, out var version)
            ? (version, numbers.Length < release.Length)
            : null;
    }
}
