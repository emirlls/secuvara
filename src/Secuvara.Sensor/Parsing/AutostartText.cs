using System.Xml;
using System.Xml.Linq;

namespace Secuvara.Sensor.Parsing;

/// <summary>Finds the command in files that make the system start programs.</summary>
internal static class AutostartText
{
    private const string UnitCommand = "ExecStart=";
    private const string DesktopCommand = "Exec=";

    public static string? OfUnit(string text) =>
        Lines(text).FirstOrDefault(line => line.StartsWith(UnitCommand, StringComparison.Ordinal))?[UnitCommand.Length..];

    /// <summary>Returns the command of a .desktop autostart entry.</summary>
    public static string? OfDesktop(string text) =>
        Lines(text).FirstOrDefault(line => line.StartsWith(DesktopCommand, StringComparison.Ordinal))?[DesktopCommand.Length..];

    /// <summary>Returns the first job, or the first command of a script.</summary>
    public static string? OfCron(string text) => Lines(text).FirstOrDefault(line => !IsSetting(line));

    public static string? OfWindowsTask(string text)
    {
        try
        {
            var root = XDocument.Parse(text).Root!;
            return Find(root, "Command") is { } command ? $"{command} {Find(root, "Arguments")}".TrimEnd() : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries).Where(line => line.Length > 0 && line[0] != '#');

    // PATH=/usr/bin
    private static bool IsSetting(string line) =>
        line.IndexOf('=', StringComparison.Ordinal) is > 0 and var end
        && line[..end].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or ' ')
        && char.IsAsciiLetter(line[0]);

    private static string? Find(XElement root, string name) =>
        root.Descendants().FirstOrDefault(element => element.Name.LocalName == name)?.Value;
}
