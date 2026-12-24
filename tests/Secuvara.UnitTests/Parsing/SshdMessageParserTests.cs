using Secuvara.Domain.Events;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class SshdMessageParserTests
{
    [Theory]
    [InlineData("Failed password for root from 203.0.113.7 port 51234 ssh2", "root", "203.0.113.7")]
    [InlineData("Failed password for invalid user admin from 203.0.113.7 port 51234 ssh2", "admin", "203.0.113.7")]
    [InlineData("Failed password for invalid user  from 203.0.113.7 port 51234 ssh2", "", "203.0.113.7")]
    [InlineData("Failed password for root from 2001:db8::7 port 51234 ssh2", "root", "2001:db8::7")]
    [InlineData("Failed keyboard-interactive/pam for root from 203.0.113.7 port 1 ssh2", "root", "203.0.113.7")]
    [InlineData("Failed none for invalid user admin from 203.0.113.7 port 1 ssh2", "admin", "203.0.113.7")] // An empty password
    public void Reads_failed_logins(string message, string user, string ip) =>
        Assert.Equal(new LoginAttempt(EventTypes.AuthenticationFailure, user, ip), SshdMessageParser.Parse(message));

    [Theory]
    [InlineData("Accepted password for deploy from 203.0.113.7 port 51234 ssh2")]
    [InlineData("Accepted publickey for deploy from 203.0.113.7 port 51234 ssh2: ED25519 SHA256:abcdef")]
    public void Reads_successful_logins(string message) =>
        Assert.Equal(
            new LoginAttempt(EventTypes.AuthenticationSuccess, "deploy", "203.0.113.7"),
            SshdMessageParser.Parse(message));

    [Fact]
    public void An_account_name_cannot_fake_the_address()
    {
        var attempt = SshdMessageParser.Parse(
            "Failed password for invalid user x from 198.51.100.1 port 22 ssh2 from 203.0.113.7 port 51234 ssh2");

        Assert.Equal("203.0.113.7", attempt!.SourceIp);
    }

    [Theory]
    [InlineData("Connection closed by 203.0.113.7 port 51234 [preauth]")]
    [InlineData("Invalid user admin from 203.0.113.7 port 51234")]
    [InlineData("Failed publickey for root from 203.0.113.7 port 51234 ssh2")]
    [InlineData("Server listening on 0.0.0.0 port 22.")]
    [InlineData("")]
    public void Ignores_messages_that_are_not_a_password_attempt(string message) =>
        Assert.Null(SshdMessageParser.Parse(message));
}
