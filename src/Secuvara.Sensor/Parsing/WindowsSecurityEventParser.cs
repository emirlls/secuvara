using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Secuvara.Sensor.Parsing;

/// <summary>Reads records of the Windows security log from their XML form.</summary>
public static class WindowsSecurityEventParser
{
    public const int LogCleared = 1102;
    public const int LogonSucceeded = 4624;
    public const int LogonFailed = 4625;

    // Network, network with a clear text password, and remote desktop.
    private static readonly HashSet<string> s_remoteLogonTypes = ["3", "8", "10"];

    // Account names may contain characters that XML does not allow.
    private static readonly XmlReaderSettings s_xmlSettings = new() { CheckCharacters = false };

    public static CollectedEvent? Parse(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), s_xmlSettings);
        var root = XDocument.Load(reader).Root!;
        var system = Child(root, "System");

        return int.Parse(Child(system, "EventID").Value, CultureInfo.InvariantCulture) switch
        {
            LogonFailed => ParseLogon(root, system, CollectedEventTypes.AuthenticationFailure),
            LogonSucceeded => ParseLogon(root, system, CollectedEventTypes.AuthenticationSuccess),
            LogCleared => ParseLogCleared(root, system),
            _ => null,
        };
    }

    private static CollectedEvent? ParseLogon(XElement root, XElement system, string type)
    {
        var data = Child(root, "EventData").Elements()
            .Where(element => element.Attribute("Name") is not null)
            .ToDictionary(element => element.Attribute("Name")!.Value, element => element.Value);
        var logonType = data.GetValueOrDefault("LogonType", string.Empty);
        var user = data.GetValueOrDefault("TargetUserName", string.Empty);
        var ip = data.GetValueOrDefault("IpAddress") is { Length: > 1 } address ? address : null;

        if (!s_remoteLogonTypes.Contains(logonType)
            || (type == CollectedEventTypes.AuthenticationSuccess && (ip is null || IsBackgroundAccount(user))))
        {
            return null;
        }

        var status = data.TryGetValue("Status", out var code) ? $" Status={code}" : string.Empty;

        return Create(system, type, ip, user, $"LogonType={logonType}{status}");
    }

    // Computers and anonymous sessions log on constantly, and never with a guessed password.
    private static bool IsBackgroundAccount(string user) =>
        user.EndsWith('$') || user.Equals("ANONYMOUS LOGON", StringComparison.OrdinalIgnoreCase);

    private static CollectedEvent ParseLogCleared(XElement root, XElement system)
    {
        var user = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "SubjectUserName")?.Value;
        return Create(system, CollectedEventTypes.LogCleared, ip: null, user, details: string.Empty);
    }

    private static CollectedEvent Create(XElement system, string type, string? ip, string? user, string details)
    {
        var time = DateTimeOffset.Parse(
            Child(system, "TimeCreated").Attribute("SystemTime")!.Value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        // Record numbers can start over when the log is cleared, so the time is part of the reference.
        var sourceRef = $"Security#{Child(system, "EventRecordID").Value}@{time.UtcTicks}";
        var excerpt = $"EventID={Child(system, "EventID").Value} User={user} Ip={ip ?? "-"} {details}".TrimEnd();

        return new CollectedEvent(type, time, sourceRef, ip, user, excerpt);
    }

    private static XElement Child(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(element => element.Name.LocalName == name)
        ?? throw new FormatException($"The record has no '{name}'.");
}
