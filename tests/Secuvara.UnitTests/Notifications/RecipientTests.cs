using Secuvara.Domain.Detection;
using Secuvara.Domain.Notifications;

namespace Secuvara.UnitTests.Notifications;

public sealed class RecipientTests
{
    [Theory]
    [InlineData(Severity.High, null, true)] // Opened, or opened again.
    [InlineData(Severity.Critical, null, true)]
    [InlineData(Severity.Medium, null, false)] // Below what the recipient asked for.
    [InlineData(Severity.High, Severity.Medium, true)] // Has only now become serious enough.
    [InlineData(Severity.High, Severity.High, false)] // More of the same.
    [InlineData(Severity.Critical, Severity.High, true)] // Became critical.
    [InlineData(Severity.Critical, Severity.Critical, false)]
    public void Hears_once_about_an_incident_and_again_when_it_becomes_critical(
        Severity severity, Severity? before, bool expected) =>
        Assert.Equal(expected, Recipient(Severity.High).WantsNotice(severity, before));

    [Fact]
    public void Hears_nothing_at_once_when_not_asked_for() =>
        Assert.False(Recipient(null).WantsNotice(Severity.Critical, before: null));

    private static Recipient Recipient(Severity? immediateFrom) => new()
    {
        Address = "a@example.com",
        Name = "A",
        Language = "en",
        ImmediateFrom = immediateFrom,
        Digest = DigestFrequency.Never,
        Detail = DetailLevel.Technical,
        DigestedUntilUtc = DateTimeOffset.UnixEpoch,
    };
}
