using Secuvara.Contracts.Remote;

namespace Secuvara.UnitTests.Remote;

public sealed class JoinCodeTests
{
    private static readonly JoinCode s_code =
        new([.. Enumerable.Range(0, 16).Select(i => (byte)i)], string.Concat(Enumerable.Repeat("AB", 32)));

    [Fact]
    public void A_code_survives_being_typed()
    {
        Assert.Equal(64, s_code.ToString().Length);
        Assert.True(JoinCode.TryParse($"  {s_code}\r\n", out var parsed));
        Assert.Equal(s_code.Secret, parsed.Secret);
        Assert.Equal(s_code.ServerFingerprint, parsed.ServerFingerprint);
    }

    [Fact]
    public void Something_else_is_no_code()
    {
        var text = s_code.ToString();

        Assert.False(JoinCode.TryParse("", out _));
        Assert.False(JoinCode.TryParse(text[..^1], out _));
        Assert.False(JoinCode.TryParse(text + "AAAA", out _));
        Assert.False(JoinCode.TryParse(text[..^1] + "!", out _));
    }
}
