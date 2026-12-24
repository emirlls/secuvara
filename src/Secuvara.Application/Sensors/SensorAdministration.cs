using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <summary>Decides which sensors on other machines may report to this server.</summary>
public sealed class SensorAdministration(
    ISensorStore store,
    SensorDirectory directory,
    SensorInvitations invitations,
    SensorMonitor monitor,
    EventIngestion ingestion,
    TimeProvider timeProvider) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(initialCount: 1);

    /// <summary>Must finish before the first sensor can connect.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken) =>
        directory.Replace(await store.ListAsync(cancellationToken));

    /// <summary>Lets one sensor join under this name.</summary>
    public InvitationResult Invite(Actor actor, string name)
    {
        if (!JoinedSensor.IsValidName(name))
        {
            return new InvitationResult(InvitationError.InvalidName);
        }

        return directory.FindId(name) is null
            ? new InvitationResult(InvitationError.None, invitations.Create(name, actor.Name))
            : new InvitationResult(InvitationError.NameTaken);
    }

    /// <summary>Returns null when nobody expects the sensor.</summary>
    /// <param name="secret">What proves that somebody does.</param>
    /// <param name="fingerprint">The certificate with which it is connected.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<JoinedSensor?> JoinAsync(byte[] secret, string fingerprint, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            // A certificate stands for one machine only.
            if (directory.Find(fingerprint) is not null
                || !invitations.TryAccept(secret, out var invitation)
                || directory.FindId(invitation.Name) is not null)
            {
                return null;
            }

            var now = timeProvider.GetUtcNow();
            var sensor = await store.AddAsync(
                new JoinedSensor { Name = invitation.Name, Fingerprint = fingerprint, JoinedAtUtc = now },
                AuditEntry.Create(now, new Actor(invitation.InvitedBy), AuditActions.SensorJoined, invitation.Name),
                cancellationToken);

            directory.Replace([.. directory.Joined, sensor]);
            return sensor;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Refuses everything from the sensor from now on. Returns false when there is no such sensor.</summary>
    public async Task<bool> RevokeAsync(Actor actor, long id, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            if (directory.Joined.FirstOrDefault(sensor => sensor.Id == id) is not { } sensor)
            {
                return false;
            }

            await store.RemoveAsync(
                id,
                AuditEntry.Create(timeProvider.GetUtcNow(), actor, AuditActions.SensorRevoked, sensor.Name),
                cancellationToken);

            directory.Replace([.. directory.Joined.Where(other => other.Id != id)]);
            monitor.Forget(id);
            await ingestion.ForgetAsync(id, cancellationToken);
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}

/// <param name="Error">Why there is no invitation.</param>
/// <param name="Secret">What the sensor has to know. Null after an error.</param>
public sealed record InvitationResult(InvitationError Error, byte[]? Secret = null);

public enum InvitationError
{
    None,
    InvalidName,

    /// <summary>This machine or a joined sensor is called like this.</summary>
    NameTaken,
}
