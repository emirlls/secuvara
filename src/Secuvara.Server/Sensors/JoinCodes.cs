using Secuvara.Application.Access;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;

namespace Secuvara.Server.Sensors;

/// <summary>Creates what a person carries to a machine that shall join.</summary>
internal sealed class JoinCodes(
    SensorAdministration sensors, SensorListenerOptions listener, IServiceProvider services)
{
    /// <summary>Null when the startup file does not let sensors connect.</summary>
    private readonly ServerIdentity? _identity = services.GetService<ServerIdentity>();

    public bool IsListening => _identity is not null;

    public int Port => listener.Port;

    public JoinCodeResult Create(Actor actor, string name)
    {
        if (_identity is null)
        {
            return new JoinCodeResult(JoinCodeError.NotListening);
        }

        var invitation = sensors.Invite(actor, name);

        return invitation.Error switch
        {
            InvitationError.None => new JoinCodeResult(
                JoinCodeError.None, new JoinCode(invitation.Secret!, _identity.Fingerprint).ToString()),
            InvitationError.NameTaken => new JoinCodeResult(JoinCodeError.NameTaken),
            _ => new JoinCodeResult(JoinCodeError.InvalidName),
        };
    }
}

/// <param name="Error">Why there is no code.</param>
/// <param name="Code">Must not be written down anywhere. Null after an error.</param>
internal sealed record JoinCodeResult(JoinCodeError Error, string? Code = null);

internal enum JoinCodeError
{
    None,
    NotListening,
    InvalidName,
    NameTaken,
}
