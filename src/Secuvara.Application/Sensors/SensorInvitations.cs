using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace Secuvara.Application.Sensors;

/// <summary>
/// The secrets with which new sensors prove that somebody expects them. They are only kept in
/// memory, work once and for a short time, and are bound to a name. Safe for concurrent use.
/// </summary>
public sealed class SensorInvitations(TimeProvider timeProvider)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    public const int SecretBytes = 16;

    private readonly Lock _lock = new();
    private readonly List<Invitation> _open = [];

    /// <summary>Whether a sensor that nobody knows may be about to join.</summary>
    public bool AnyOpen
    {
        get
        {
            lock (_lock)
            {
                ForgetExpired();
                return _open.Count > 0;
            }
        }
    }

    /// <summary>Returns a new secret, which takes the place of an earlier one for the same name.</summary>
    public byte[] Create(string name, string invitedBy)
    {
        var secret = RandomNumberGenerator.GetBytes(SecretBytes);

        lock (_lock)
        {
            ForgetExpired();
            _open.RemoveAll(invitation => string.Equals(invitation.Name, name, StringComparison.OrdinalIgnoreCase));
            _open.Add(new Invitation(name, invitedBy, SHA256.HashData(secret), timeProvider.GetTimestamp()));
        }

        return secret;
    }

    /// <summary>Uses up the invitation, so that of two sensors with the same secret only one can join.</summary>
    public bool TryAccept(ReadOnlySpan<byte> secret, [NotNullWhen(true)] out Invitation? accepted)
    {
        var hash = SHA256.HashData(secret);

        lock (_lock)
        {
            ForgetExpired();
            accepted = _open.Find(invitation => CryptographicOperations.FixedTimeEquals(invitation.SecretHash, hash));
            return accepted is not null && _open.Remove(accepted);
        }
    }

    private void ForgetExpired() =>
        _open.RemoveAll(invitation => timeProvider.GetElapsedTime(invitation.CreatedAt) > Lifetime);

    public sealed record Invitation(string Name, string InvitedBy, byte[] SecretHash, long CreatedAt);
}
