using System.Net;
using System.Text.RegularExpressions;
using Secuvara.Domain.Events;

namespace Secuvara.Domain.Devices;

/// <summary>
/// Reads what routers and firewalls write about refused connections and logins: Linux based ones
/// (OpenWrt, UniFi, EdgeOS), pfSense and OPNsense, MikroTik, FortiGate and Cisco. Everything else is
/// ignored. Attackers choose the names they try to log in with, so a failure is looked for before a
/// success, and the last address in a message counts, which is the one the device wrote.
/// </summary>
public static partial class DeviceMessage
{
    private static readonly string[] s_allowed = ["ALLOW", "ACCEPT", "AUDIT"];
    private static readonly string[] s_refused = ["DROP", "DENY", "DENIED", "REJECT", "BLOCK"];

    /// <summary>Returns null for a message that is not about an attack, or not understood.</summary>
    public static DeviceFact? Read(string message) => ReadText(
        // Newer devices, such as OPNsense, put more in front of the text (RFC 5424).
        NewHeader().Match(message) is { Success: true } header
            ? $"{header.Groups["program"].Value}: {header.Groups["text"].Value.TrimStart('\uFEFF')}"
            : message);

    private static DeviceFact? ReadText(string message) =>
        SshServer().Match(message) is { Success: true } ssh ? ReadSshLogin(ssh.Groups["text"].Value)
        : PfSense().Match(message) is { Success: true } filter ? ReadPfSense(filter.Groups["fields"].Value.Split(','))
        : CiscoTag().Match(message) is { Success: true } cisco ? ReadCisco(cisco.Groups["code"].Value, cisco.Groups["text"].Value)
        : message.Contains("logid=", StringComparison.Ordinal) ? ReadFortiGate(message)
        : message.Contains(" SRC=", StringComparison.Ordinal) ? ReadNetfilter(message)
        : ReadMikroTik(message);

    private static DeviceFact? ReadSshLogin(string text) =>
        Login(SshFailed().Match(text), EventTypes.AuthenticationFailure)
        ?? Login(DropbearFailed().Match(text), EventTypes.AuthenticationFailure)
        ?? Login(SshAccepted().Match(text), EventTypes.AuthenticationSuccess)
        ?? Login(DropbearAccepted().Match(text), EventTypes.AuthenticationSuccess);

    private static DeviceFact? ReadNetfilter(string message)
    {
        var start = message.IndexOf("IN=", StringComparison.Ordinal);

        if (start < 0 || IsAllowed(message[..start]))
        {
            return null;
        }

        var words = message[start..].Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // Without an interface it came in through, the device itself is the source.
        return string.IsNullOrEmpty(Find("IN"))
            ? null
            : RefusedConnection.Read(
                Find("PROTO"),
                Find("SRC"),
                Find("DST"),
                Find("SPT"),
                Find("DPT"),
                isAnswer: words.Contains("ACK") || words.Contains("RST"));

        string? Find(string name) =>
            words.FirstOrDefault(word => word.StartsWith($"{name}=", StringComparison.Ordinal))?[(name.Length + 1)..];
    }

    // EdgeOS and UniFi end the name of a rule with its action: [WAN_LOCAL-default-D], [WAN_IN-10-A],
    // [LAN_IN-A-2000].
    private static bool IsAllowed(string prefix) =>
        s_allowed.Any(word => prefix.Contains(word, StringComparison.OrdinalIgnoreCase))
        || AllowingRule().IsMatch(prefix);

    // https://docs.netgate.com/pfsense/en/latest/monitoring/logs/raw-filter-format.html
    private static DeviceFact? ReadPfSense(string[] fields)
    {
        const int Action = 6;
        const int Direction = 7;
        const int IpVersion = 8;

        if (fields.Length <= IpVersion || fields[Action] is not ("block" or "reject") || fields[Direction] != "in")
        {
            return null;
        }

        var (protocol, addresses) = fields[IpVersion] == "4" ? (16, 18) : (12, 15);

        return fields.Length < addresses + 5
            ? null
            : RefusedConnection.Read(
                fields[protocol],
                fields[addresses],
                fields[addresses + 1],
                fields[addresses + 2],
                fields[addresses + 3],
                isAnswer: fields.ElementAtOrDefault(addresses + 5)?.AsSpan().ContainsAny('A', 'R') == true);
    }

    private static DeviceFact? ReadFortiGate(string message)
    {
        var fields = FortiGateField().Matches(message)
            .GroupBy(match => match.Groups["name"].Value, match => match.Groups["quoted"].Success ? match.Groups["quoted"].Value : match.Groups["plain"].Value)
            .ToDictionary(group => group.Key, group => group.First());

        if (Find("type") == "traffic")
        {
            return Find("action") is "deny" or "blocked"
                ? RefusedConnection.Read(
                    Find("proto"), Find("srcip"), Find("dstip"), Find("srcport"), Find("dstport"), isAnswer: false)
                : null;
        }

        // The first digits of the number name the log, the last six the message.
        var type = Find("logid") is { Length: >= 6 } id
            ? id[^6..] switch
            {
                "032002" => EventTypes.AuthenticationFailure,
                "032001" => EventTypes.AuthenticationSuccess,
                _ => null,
            }
            : null;

        return type is null || Address(Find("srcip")) is not { } source
            ? null
            : new DeviceFact(type, source, Find("user"));

        string? Find(string name) => fields.GetValueOrDefault(name);
    }

    private static DeviceFact? ReadCisco(string code, string text) => code switch
    {
        "SEC_LOGIN-4-LOGIN_FAILED" => Login(CiscoLogin().Match(text), EventTypes.AuthenticationFailure),
        "SEC_LOGIN-5-LOGIN_SUCCESS" => Login(CiscoLogin().Match(text), EventTypes.AuthenticationSuccess),
        "SEC-6-IPACCESSLOGP" => Refused(CiscoAccessList().Match(text)),
        "ASA-6-605004" => Login(AsaLogin().Match(text), EventTypes.AuthenticationFailure),
        "ASA-6-605005" => Login(AsaLogin().Match(text), EventTypes.AuthenticationSuccess),
        "ASA-4-106023" => Refused(AsaDenied().Match(text)),
        _ => null,
    };

    private static DeviceFact? ReadMikroTik(string message)
    {
        var fact = Login(MikroTikFailed().Match(message), EventTypes.AuthenticationFailure);

        if (fact is not null || message.Contains("login failure", StringComparison.Ordinal))
        {
            return fact;
        }

        var refused = MikroTikFirewall().Match(message);

        if (!refused.Success)
        {
            return Login(MikroTikAccepted().Match(message), EventTypes.AuthenticationSuccess);
        }

        // Only the text that somebody chose for the rule says what happened to the packet.
        var prefix = refused.Groups["prefix"].Value;

        return s_refused.Any(word => prefix.Contains(word, StringComparison.OrdinalIgnoreCase))
            ? Refused(refused, isAnswer: refused.Groups["flags"].Value.Contains("ACK", StringComparison.Ordinal)
                || refused.Groups["flags"].Value.Contains("RST", StringComparison.Ordinal))
            : null;
    }

    private static DeviceFact? Login(Match match, string type) =>
        match.Success && Address(match.Groups["ip"].Value) is { } source
            ? new DeviceFact(type, source, match.Groups["user"] is { Success: true, Length: > 0 } user ? user.Value : null)
            : null;

    private static DeviceFact? Refused(Match match, bool isAnswer = false) => match.Success
        ? RefusedConnection.Read(
            match.Groups["protocol"].Value,
            Address(match.Groups["ip"].Value),
            Address(match.Groups["to"].Value),
            match.Groups["from"].Value,
            match.Groups["port"].Value,
            isAnswer)
        : null;

    private static string? Address(string? text) =>
        IPAddress.TryParse(text?.Trim('[', ']'), out var address)
            ? $"{(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address)}"
            : null;

    private const RegexOptions Options = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.Singleline;

    [GeneratedRegex(@"^<\d+>1 \S+ \S+ (?<program>\S+) \S+ \S+ (?:-|(?:\[[^\]]*\])+) (?<text>.*)$", Options)]
    private static partial Regex NewHeader();

    [GeneratedRegex(@"-A(?:-\d+)?\]", Options)]
    private static partial Regex AllowingRule();

    // The first name of a program counts. A later one may be part of what an attacker typed.
    [GeneratedRegex(@"^[^:]*(?::\d\d)*[^:]*\b(?:sshd|sshd-session|dropbear)(?:\[\d+\])?: (?<text>.*)$", Options)]
    private static partial Regex SshServer();

    [GeneratedRegex(@"^Failed (?:password|none|keyboard-interactive/pam) for (?:invalid user )?(?<user>.*) from (?<ip>\S+) port \d+(?: ssh2)?$", Options)]
    private static partial Regex SshFailed();

    [GeneratedRegex(@"^Accepted \S+ for (?<user>.*) from (?<ip>\S+) port \d+(?: ssh2)?(?:: .*)?$", Options)]
    private static partial Regex SshAccepted();

    [GeneratedRegex(@"^(?:Bad (?:password|PAM password) attempt for '(?<user>.*)'|Login attempt for nonexistent user(?: '.*')?) from (?<ip>\S+):\d+$", Options)]
    private static partial Regex DropbearFailed();

    [GeneratedRegex(@"^(?:Password|PAM password|Pubkey) auth succeeded for '(?<user>.*)'(?: with .*)? from (?<ip>\S+):\d+$", Options)]
    private static partial Regex DropbearAccepted();

    [GeneratedRegex(@"\bfilterlog(?:\[\d+\]:?|:)? (?<fields>\d*,.*)$", Options)]
    private static partial Regex PfSense();

    [GeneratedRegex(@"^[^%]*%(?<code>[A-Z_]+-\d-\w+): (?<text>.*)$", Options)]
    private static partial Regex CiscoTag();

    [GeneratedRegex(@"\[user: (?<user>.*)\] \[Source: (?<ip>\S+)\] \[localport: ", Options)]
    private static partial Regex CiscoLogin();

    [GeneratedRegex(@" denied (?<protocol>tcp|udp) (?<ip>[^\s(]+)\((?<from>\d+)\) (?:\S+ )?-> (?<to>[^\s(]+)\((?<port>\d+)\)", Options)]
    private static partial Regex CiscoAccessList();

    [GeneratedRegex(@"^Login (?:denied|permitted) from (?<ip>\S+)/\d+ to \S+ for user ""(?<user>.*)""", Options)]
    private static partial Regex AsaLogin();

    [GeneratedRegex(@"^Deny (?<protocol>tcp|udp) src [^\s:]+:(?<ip>[^\s/]+)/(?<from>\d+)(?:\(.*\))? dst [^\s:]+:(?<to>[^\s/]+)/(?<port>\d+)", Options)]
    private static partial Regex AsaDenied();

    [GeneratedRegex(@"(?<name>[a-z_]+)=(?:""(?<quoted>[^""]*)""|(?<plain>[^\s""]*))", Options)]
    private static partial Regex FortiGateField();

    [GeneratedRegex(@"\blogin failure for user (?<user>.*) from (?<ip>\S+) via \S+$", Options)]
    private static partial Regex MikroTikFailed();

    [GeneratedRegex(@"\buser (?<user>.*) logged in from (?<ip>\S+) via \S+$", Options)]
    private static partial Regex MikroTikAccepted();

    [GeneratedRegex(@"^(?<prefix>.*) ?\b(?:input|forward): in:\S+ .*proto (?<protocol>TCP|UDP)(?: \((?<flags>[A-Z,]*)\))?, (?<ip>\S+):(?<from>\d+)->(?<to>\S+):(?<port>\d+),", Options)]
    private static partial Regex MikroTikFirewall();
}
