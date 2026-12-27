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

    [Theory]
    [InlineData("0.11.0", "0.10.0", true)]
    [InlineData("0.10.0", "0.9.1", true)]
    [InlineData("1.0.0", "1.0.0-rc.1", true)]
    [InlineData("0.10.0", "0.10.0", false)]
    [InlineData("0.10.0+abc", "0.10.0", false)]
    [InlineData("0.9.9", "0.10.0", false)]
    [InlineData("1.0.0-rc.1", "1.0.0", false)]
    [InlineData("nightly", "0.10.0", false)]
    [InlineData("99", "0.10.0", false)]
    public void Knows_which_version_is_newer(string left, string right, bool isNewer)
    {
        Assert.True(SoftwareVersion.TryParse(left, out var first));
        Assert.True(SoftwareVersion.TryParse(right, out var second));
        Assert.Equal(isNewer, first.IsNewerThan(second));
    }

    [Fact]
    public void Rejects_text_longer_than_the_limit() =>
        Assert.False(SoftwareVersion.TryParse(new string('1', SoftwareVersion.MaxLength + 1), out _));
}
