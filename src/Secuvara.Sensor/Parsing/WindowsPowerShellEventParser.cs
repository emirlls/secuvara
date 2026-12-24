namespace Secuvara.Sensor.Parsing;

/// <summary>Finds PowerShell scripts with contents that attackers use, in the PowerShell log.</summary>
public static class WindowsPowerShellEventParser
{
    public const int ScriptBlockLogged = 4104;

    public static CollectedEvent? Parse(string xml)
    {
        var record = WindowsEventRecord.Parse(xml);

        if (record.Id != ScriptBlockLogged
            || record.Find("ScriptBlockText") is not { } script
            || ExecutionIndicators.InScript(script) is not { } indicator)
        {
            return null;
        }

        return new CollectedEvent(
            CollectedEventTypes.SuspiciousPowerShell,
            record.TimeUtc,
            record.Reference("PowerShell"),
            SourceIp: null,
            User: null,
            $"Pattern={indicator} Script={CommandText.Mask(Shorten(script))}")
        {
            Target = record.Find("Path") is { Length: > 0 } path ? path : indicator,
        };
    }

    // Script blocks can be very long; the pattern and a window around it are enough for a person.
    private static string Shorten(string script) => script.Length <= 400 ? script : script[..400];
}
