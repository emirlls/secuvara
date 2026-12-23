using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Linux;

/// <summary>What is worth reading in the systemd journal.</summary>
internal static class JournalSources
{
    // OpenSSH 9.8 moved logins into a program of their own.
    public static JournalSource CreateLogins() => new("journal/sshd", ByRoot("sshd", "sshd-session"), ToLogin);

    public static JournalSource CreateAccounts(Func<string, string?> findUser) =>
        new("journal/accounts", ByRoot("useradd", "usermod", "gpasswd"), entry => ToNewAdministrator(entry, findUser));

    public static JournalSource CreateFirewall(TimeProvider timeProvider)
    {
        var parser = new KernelFirewallParser(new BlockedConnections(timeProvider));
        return new("firewall/linux", ["_TRANSPORT=kernel"], entry => parser.Parse(entry.Message, entry.TimeUtc, entry.Cursor));
    }

    private static string[] ByRoot(params string[] programs) =>
        [.. programs.SelectMany(program => new[] { "+", "_UID=0", $"_COMM={program}" }).Skip(1)];

    private static CollectedEvent? ToLogin(JournalEntry entry) =>
        SshdMessageParser.Parse(entry.Message) is { } attempt
            ? new CollectedEvent(
                attempt.Type, entry.TimeUtc, entry.Cursor, attempt.SourceIp, attempt.User, $"sshd: {entry.Message}")
            : null;

    private static CollectedEvent? ToNewAdministrator(JournalEntry entry, Func<string, string?> findUser)
    {
        if (AccountMessageParser.Parse(entry.Message) is not { } added)
        {
            return null;
        }

        // The message names root after "sudo". Whoever logged in says more.
        var by = (entry.LoginUserId is { } id ? findUser(id) : null) ?? added.By;

        return new CollectedEvent(
            CollectedEventTypes.AdministratorAdded,
            entry.TimeUtc,
            entry.Cursor,
            SourceIp: null,
            by,
            by is null ? entry.Message : $"{entry.Message} (by {by})")
        {
            Target = added.Account,
        };
    }
}
