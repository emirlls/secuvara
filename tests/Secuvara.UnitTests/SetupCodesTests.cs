using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Users;

namespace Secuvara.UnitTests;

public sealed class SetupCodesTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly SetupCodes _codes;

    public SetupCodesTests() => _codes = new SetupCodes(_time);

    [Fact]
    public void Nothing_is_valid_before_a_code_was_created() => Assert.False(_codes.IsValid(string.Empty));

    [Fact]
    public void Accepts_the_code_however_it_is_typed()
    {
        var code = _codes.Create();

        Assert.True(_codes.IsValid(code));
        Assert.True(_codes.IsValid($" {code.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant()} "));
    }

    [Fact]
    public void A_code_expires()
    {
        var code = _codes.Create();
        _time.Advance(SetupCodes.Lifetime);
        Assert.True(_codes.IsValid(code));

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(_codes.IsValid(code));
    }

    [Fact]
    public void A_new_code_replaces_the_previous_one()
    {
        var first = _codes.Create();
        _codes.Create();

        Assert.False(_codes.IsValid(first));
    }

    [Fact]
    public void Guessing_makes_the_code_useless()
    {
        var code = _codes.Create();

        for (var i = 0; i < 10; i++)
        {
            Assert.False(_codes.IsValid("wrong"));
        }

        Assert.False(_codes.IsValid(code));
    }
}
