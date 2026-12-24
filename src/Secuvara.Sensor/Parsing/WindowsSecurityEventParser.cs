using System.Text.RegularExpressions;

namespace Secuvara.Sensor.Parsing;

/// <summary>Reads records of the Windows security log from their XML form.</summary>
public static partial class WindowsSecurityEventParser
{
    public const int LogCleared = 1102;
    public const int LogonSucceeded = 4624;
    public const int LogonFailed = 4625;
    public const int GlobalGroupMemberAdded = 4728;
    public const int LocalGroupMemberAdded = 4732;
    public const int UniversalGroupMemberAdded = 4756;

    // Network, network with a clear text password, and remote desktop.
    private static readonly HashSet<string> s_remoteLogonTypes = ["3", "8", "10"];

    /// <param name="xml">The record.</param>
    /// <param name="findAccount">Finds the name for the number (SID) of an account.</param>
    /// <param name="findRemoteDesktopAddress">
    /// Finds the address of a failed login at this time. Windows often leaves it out for remote desktop.
    /// </param>
    public static CollectedEvent? Parse(
        string xml,
        Func<string, string?>? findAccount = null,
        Func<DateTimeOffset, string?>? findRemoteDesktopAddress = null)
    {
        var record = WindowsEventRecord.Parse(xml);

        return record.Id switch
        {
            LogonFailed => ParseLogon(record, CollectedEventTypes.AuthenticationFailure, findRemoteDesktopAddress),
            LogonSucceeded => ParseLogon(record, CollectedEventTypes.AuthenticationSuccess),
            LogCleared => ParseLogCleared(record),
            GlobalGroupMemberAdded or LocalGroupMemberAdded or UniversalGroupMemberAdded =>
                ParseMemberAdded(record, findAccount),
            _ => null,
        };
    }

    private static CollectedEvent? ParseLogon(
        WindowsEventRecord record, string type, Func<DateTimeOffset, string?>? findRemoteDesktopAddress = null)
    {
        var logonType = record.Find("LogonType") ?? string.Empty;
        var user = record.Find("TargetUserName") ?? string.Empty;
        var ip = record.Find("IpAddress");

        if (!s_remoteLogonTypes.Contains(logonType)
            || (type == CollectedEventTypes.AuthenticationSuccess
                && (ip is null || WindowsEventRecord.IsBackgroundAccount(user))))
        {
            return null;
        }

        var status = record.Find("Status") is { } code ? $" Status={code}" : string.Empty;

        var origin = string.Empty;

        // Remote desktop asks for the password over the network first, which has a type of its own.
        if (ip is null && logonType is "3" or "10" && findRemoteDesktopAddress?.Invoke(record.TimeUtc) is { } found)
        {
            ip = found;
            origin = " IpFrom=RdpCoreTS";
        }

        return Create(record, type, ip, user, $"LogonType={logonType}{status}{origin}");
    }

    private static CollectedEvent ParseLogCleared(WindowsEventRecord record) =>
        Create(record, CollectedEventTypes.LogCleared, ip: null, record.Find("SubjectUserName"), details: string.Empty);

    // The numbers of the groups are the same everywhere. Their names depend on the language of Windows.
    private static CollectedEvent? ParseMemberAdded(WindowsEventRecord record, Func<string, string?>? findAccount)
    {
        if (record.Find("TargetSid") is not { } group || !AdministratorGroup().IsMatch(group))
        {
            return null;
        }

        var member = record.Find("MemberSid") is { } sid ? findAccount?.Invoke(sid) ?? sid : record.Find("MemberName");
        var collected = Create(
            record,
            CollectedEventTypes.AdministratorAdded,
            ip: null,
            record.Find("SubjectUserName"),
            $"Added={member} Group={record.Find("TargetUserName")}");

        return collected with { User = record.FindPerson("SubjectUserName"), Target = member };
    }

    private static CollectedEvent Create(
        WindowsEventRecord record, string type, string? ip, string? user, string details) => new(
            type,
            record.TimeUtc,
            record.Reference("Security"),
            ip,
            user,
            $"EventID={record.Id} User={user} Ip={ip ?? "-"} {details}".TrimEnd());

    // Local administrators, and the domain, schema and enterprise administrators
    [GeneratedRegex(@"\A(S-1-5-32-544|S-1-5-21-[0-9-]+-(512|518|519))\z")]
    private static partial Regex AdministratorGroup();
}
