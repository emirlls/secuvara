using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Secuvara.Sensor.Parsing;

/// <summary>A record of a Windows event log.</summary>
internal sealed class WindowsEventRecord
{
    // Account names may contain characters that XML does not allow.
    private static readonly XmlReaderSettings s_xmlSettings = new() { CheckCharacters = false };

    private readonly XElement _system;
    private readonly Dictionary<string, string> _data;

    private WindowsEventRecord(XElement root)
    {
        _system = Child(root, "System");
        _data = root.Elements().Where(element => element != _system).Descendants()
            .Where(element => !element.HasElements)
            .GroupBy(element => element.Attribute("Name")?.Value ?? element.Name.LocalName, element => element.Value)
            .ToDictionary(group => group.Key, group => group.First());

        Id = int.Parse(Child(_system, "EventID").Value, CultureInfo.InvariantCulture);
        TimeUtc = DateTimeOffset.Parse(
            Child(_system, "TimeCreated").Attribute("SystemTime")!.Value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }

    public int Id { get; }

    public DateTimeOffset TimeUtc { get; }

    /// <summary>The number (SID) of the account that caused the record, when Windows knows it.</summary>
    public string? UserId =>
        _system.Elements().FirstOrDefault(element => element.Name.LocalName == "Security")?.Attribute("UserID")?.Value;

    /// <exception cref="FormatException">The record is not in the expected format.</exception>
    /// <exception cref="XmlException">The text is not XML.</exception>
    public static WindowsEventRecord Parse(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), s_xmlSettings);
        return new WindowsEventRecord(XDocument.Load(reader).Root!);
    }

    /// <summary>Computers and services act constantly, and nobody can log in as one of them.</summary>
    public static bool IsBackgroundAccount(string user) =>
        user.EndsWith('$')
        || user.Equals("ANONYMOUS LOGON", StringComparison.OrdinalIgnoreCase)
        || user.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the value, or null when it is empty. Windows writes a dash for that.</summary>
    public string? Find(string name) => _data.GetValueOrDefault(name) is { Length: > 0 } value && value != "-" ? value : null;

    /// <summary>Returns the name of an account unless it belongs to the system.</summary>
    public string? FindPerson(string name) => Find(name) is { } user && !IsBackgroundAccount(user) ? user : null;

    // Record numbers can start over when the log is cleared, so the time is part of the reference.
    public string Reference(string log) => $"{log}#{Child(_system, "EventRecordID").Value}@{TimeUtc.UtcTicks}";

    private static XElement Child(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(element => element.Name.LocalName == name)
        ?? throw new FormatException($"The record has no '{name}'.");
}
