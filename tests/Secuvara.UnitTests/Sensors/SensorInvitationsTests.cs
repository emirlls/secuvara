using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Sensors;

namespace Secuvara.UnitTests.Sensors;

public sealed class SensorInvitationsTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly SensorInvitations _invitations;

    public SensorInvitationsTests() => _invitations = new SensorInvitations(_time);

    [Fact]
    public void An_invitation_works_once_and_says_for_whom_it_is()
    {
        var secret = _invitations.Create("web-1", "admin");

        Assert.True(_invitations.TryAccept(secret, out var accepted));
        Assert.Equal(("web-1", "admin"), (accepted.Name, accepted.InvitedBy));
        Assert.False(_invitations.TryAccept(secret, out _));
        Assert.False(_invitations.AnyOpen);
    }

    [Fact]
    public void An_invitation_expires()
    {
        var secret = _invitations.Create("web-1", "admin");
        Assert.True(_invitations.AnyOpen);

        _time.Advance(SensorInvitations.Lifetime + TimeSpan.FromSeconds(1));

        Assert.False(_invitations.AnyOpen);
        Assert.False(_invitations.TryAccept(secret, out _));
    }

    [Fact]
    public void A_new_invitation_replaces_the_one_for_the_same_name()
    {
        var first = _invitations.Create("web-1", "admin");
        var second = _invitations.Create("WEB-1", "admin");

        Assert.False(_invitations.TryAccept(first, out _));
        Assert.True(_invitations.TryAccept(second, out _));
    }

    [Fact]
    public void A_guess_does_not_use_up_an_invitation()
    {
        var secret = _invitations.Create("web-1", "admin");

        Assert.False(_invitations.TryAccept(new byte[SensorInvitations.SecretBytes], out _));
        Assert.True(_invitations.TryAccept(secret, out _));
    }
}
