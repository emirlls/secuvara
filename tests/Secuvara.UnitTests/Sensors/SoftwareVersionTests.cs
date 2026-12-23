using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Sensors;

public sealed class SoftwareVersionTests
{
    [Theory]
    [InlineData("1.0.0")]
    [InlineData("0.1.0-dev")]
    [InlineData("2.3.4-rc.1+build.5")]
    public void Accepts_semantic_versions(string value)
    {
        Assert.True(SoftwareVersion.TryParse(value, out var version));
        Assert.Equal(value, version.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.0 0")]
    [InlineData("1.0.0\n")]
    [InlineData("\u001b[31m1.0.0")]
    [InlineData("<script>")]
    public void Rejects_text_that_could_be_misused_when_displayed(string? value) =>
        Assert.False(SoftwareVersion.TryParse(value, out _));

    [Fact]
    public void Rejects_text_longer_than_the_limit() =>
        Assert.False(SoftwareVersion.TryParse(new string('1', SoftwareVersion.MaxLength + 1), out _));
}
