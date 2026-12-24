using System.Text.RegularExpressions;

namespace Secuvara.Sensor.Parsing;

/// <param name="Account">The account that got the rights.</param>
/// <param name="By">Who gave them, when the message says so.</param>
public sealed record NewAdministrator(string Account, string? By)
{
    internal CollectedEvent ToEvent(string message, DateTimeOffset time, string sourceRef) => new(
        CollectedEventTypes.AdministratorAdded,
        time,
        sourceRef,
        SourceIp: null,
        By,
        By is null ? message : $"{message} (by {By})")
    {
        Target = Account,
    };
}

/// <summary>Reads the messages of useradd, usermod and gpasswd.</summary>
public static partial class AccountMessageParser
{
    public static NewAdministrator? Parse(string message)
    {
        if (AddedToGroup().Match(message) is { Success: true } added)
        {
            return new NewAdministrator(added.Groups["user"].Value, null);
        }

        if (AddedByToGroup().Match(message) is { Success: true } addedBy)
        {
            return new NewAdministrator(addedBy.Groups["user"].Value, addedBy.Groups["by"].Value);
        }

        // Number 0 is root, whatever the account is called.
        return IsRoot().Match(message) is { Success: true } root ? new NewAdministrator(root.Groups["user"].Value, null) : null;
    }

    private const string Groups = "(sudo|wheel|admin|root)";

    [GeneratedRegex($"^add '(?<user>[^']+)' to group '{Groups}'", RegexOptions.NonBacktracking)]
    private static partial Regex AddedToGroup();

    [GeneratedRegex($@"^user (?<user>\S+) added by (?<by>\S+) to group {Groups}\b", RegexOptions.NonBacktracking)]
    private static partial Regex AddedByToGroup();

    [GeneratedRegex(@"^(new user: name=(?<user>[^,]+), UID=0,|change user '(?<user>[^']+)' UID from '\d+' to '0')", RegexOptions.NonBacktracking)]
    private static partial Regex IsRoot();
}
