using Secuvara.Application.Mail;

namespace Secuvara.UnitTests.Mail;

public sealed class MailAddressTests
{
    [Theory]
    [InlineData(" Admin@Example.com ", "admin@example.com")]
    [InlineData("a.b+c@mail.example.co.uk", "a.b+c@mail.example.co.uk")]
    [InlineData("root@localhost", "root@localhost")]
    [InlineData("INFO@EXAMPLE.COM", "info@example.com")] // Turkish would turn I into something else.
    public void Accepts_addresses(string text, string expected) => Assert.Equal(expected, MailAddresses.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("a@")]
    [InlineData("a@b@c")]
    [InlineData("Admin <a@example.com>")]
    [InlineData("a@example.com, b@example.com")]
    [InlineData("a@example.com\r\nBcc: b@example.com")]
    [InlineData("a\u0000@example.com")]
    [InlineData("\"a b\"@example.com")]
    public void Refuses_everything_else(string text) => Assert.Null(MailAddresses.Parse(text));
}
