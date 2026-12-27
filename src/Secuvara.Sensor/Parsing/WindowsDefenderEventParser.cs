namespace Secuvara.Sensor.Parsing;

/// <summary>Finds threats and switched-off protection in the log of Microsoft Defender.</summary>
public static class WindowsDefenderEventParser
{
    public const string RealtimeProtection = "real-time-protection";
    public const int ThreatDetected = 1116;
    public const int RealtimeProtectionDisabled = 5001;

    public static CollectedEvent? Parse(string xml)
    {
        var record = WindowsEventRecord.Parse(xml);

        return record.Id switch
        {
            ThreatDetected => ThreatFound(record),
            RealtimeProtectionDisabled => ProtectionDisabled(record),
            _ => null,
        };
    }

    private static CollectedEvent ThreatFound(WindowsEventRecord record)
    {
        var threat = record.Find("Threat Name") ?? record.Find("Threat ID") ?? "unknown";
        var path = record.Find("Path");
        var process = record.Find("Process Name");

        var details = string.Concat(
            path is null ? string.Empty : $" Path={CommandText.Mask(path)}",
            process is null ? string.Empty : $" Process={process}");

        return new CollectedEvent(
            CollectedEventTypes.ThreatFound,
            record.TimeUtc,
            record.Reference("Defender"),
            SourceIp: null,
            User: null,
            $"Threat={threat}{details}")
        {
            Target = threat,
        };
    }

    private static CollectedEvent ProtectionDisabled(WindowsEventRecord record) =>
        new(
            CollectedEventTypes.ProtectionDisabled,
            record.TimeUtc,
            record.Reference("Defender"),
            SourceIp: null,
            User: null,
            "The real-time protection of Microsoft Defender was turned off.")
        {
            Target = RealtimeProtection,
        };
}
