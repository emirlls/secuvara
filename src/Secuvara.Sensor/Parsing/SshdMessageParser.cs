using System.Text.RegularExpressions;

namespace Secuvara.Sensor.Parsing;

public sealed record LoginAttempt(string Type, string User, string SourceIp)
{
    internal CollectedEvent ToEvent(string message, DateTimeOffset time, string sourceRef) =>
        new(Type, time, sourceRef, SourceIp, User, $"sshd: {message}");
}

/// <summary>
/// Reads the messages of OpenSSH. Failed public keys are ignored on purpose: ordinary clients
/// offer several keys before the right one.
/// </summary>
public static class SshdMessageParser
{
    // OpenSSH writes "none" when the first password is empty.
    // The account name is chosen by the client and may look like the rest of the message.
    // The greedy group makes the last address win, which is the one written by sshd.
    private static readonly Regex s_failed = new(
        @"^Failed (?:password|none|keyboard-interactive/pam) for (?:invalid user )?(?<user>.*) from (?<ip>\S+) port \d+(?: ssh2)?$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex s_accepted = new(
        @"^Accepted \S+ for (?<user>.*) from (?<ip>\S+) port \d+(?: ssh2)?(?:: .*)?$",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    public static LoginAttempt? Parse(string message) =>
        Match(s_failed, message, CollectedEventTypes.AuthenticationFailure)
        ?? Match(s_accepted, message, CollectedEventTypes.AuthenticationSuccess);

    private static LoginAttempt? Match(Regex pattern, string message, string type)
    {
        var match = pattern.Match(message);
        return match.Success ? new LoginAttempt(type, match.Groups["user"].Value, match.Groups["ip"].Value) : null;
    }
}
