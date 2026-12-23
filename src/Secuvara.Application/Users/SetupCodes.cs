using System.Security.Cryptography;
using System.Text;

namespace Secuvara.Application.Users;

/// <summary>
/// The code that proves to the web panel that somebody controls the machine. It is only kept in
/// memory, works once and for a short time, and a new code replaces the previous one.
/// </summary>
public sealed class SetupCodes(TimeProvider timeProvider)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    // Without characters that are easily confused.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int Length = 20;
    private const int MaxFailures = 10;

    private readonly Lock _lock = new();
    private byte[]? _code;
    private long _createdAt;
    private int _failures;

    public string Create()
    {
        var code = RandomNumberGenerator.GetString(Alphabet, Length);

        lock (_lock)
        {
            _code = Encoding.UTF8.GetBytes(code);
            _createdAt = timeProvider.GetTimestamp();
            _failures = 0;
        }

        return string.Join('-', code.Chunk(5).Select(part => new string(part)));
    }

    public bool IsValid(string code)
    {
        lock (_lock)
        {
            if (_code is null)
            {
                return false;
            }

            if (timeProvider.GetElapsedTime(_createdAt) <= Lifetime
                && CryptographicOperations.FixedTimeEquals(Normalize(code), _code))
            {
                return true;
            }

            if (++_failures >= MaxFailures)
            {
                _code = null;
            }

            return false;
        }
    }

    public void Invalidate()
    {
        lock (_lock)
        {
            _code = null;
        }
    }

    private static byte[] Normalize(string code) => Encoding.UTF8.GetBytes(
        code.Replace("-", string.Empty, StringComparison.Ordinal).Trim().ToUpperInvariant());
}
