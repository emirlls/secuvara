using System.Net;
using System.Xml;

namespace Secuvara.Sensor.Parsing;

/// <summary>
/// Finds out where a failed login came from when the security log does not say it. The remote desktop
/// service keeps a log of its own, which has the address but not the account.
/// </summary>
internal static class RemoteDesktopRecords
{
    public const string LogName = "Microsoft-Windows-RemoteDesktopServices-RdpCoreTS/Operational";
    public const int Connected = 131;
    public const int Refused = 140;

    /// <summary>How long before the failed login its connection may have started.</summary>
    public static readonly TimeSpan Before = TimeSpan.FromSeconds(5);

    /// <summary>How long after the failed login the service may write about it.</summary>
    public static readonly TimeSpan After = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Returns null unless all records agree. It is better not to know an address than to accuse the wrong one.
    /// </summary>
    /// <param name="records">What the service wrote around that time, in XML form.</param>
    /// <param name="time">The time of the failed login.</param>
    public static string? FindAddress(IEnumerable<string> records, DateTimeOffset time)
    {
        var around = records.Select(TryParse).OfType<WindowsEventRecord>()
            .Where(record => record.TimeUtc >= time - Before && record.TimeUtc <= time + After)
            .ToList();
        var refused = around.Where(record => record.Id == Refused).ToList();

        // Windows does not write about every refusal. A new connection is the next best sign.
        return refused.Count > 0
            ? FindOnly(refused.Select(record => record.Find("IPString")))
            : FindOnly(around
                .Where(record => record.Id == Connected && record.TimeUtc <= time)
                .Select(record => record.Find("ClientIP")));
    }

    private static string? FindOnly(IEnumerable<string?> addresses) =>
        addresses.Select(ToAddress).Distinct().Take(2).ToList() is [{ } only] ? only : null;

    // 203.0.113.7:50123 or [2001:db8::7]:50123 for connections, without the port for refusals
    private static string? ToAddress(string? text) =>
        IPEndPoint.TryParse(text ?? string.Empty, out var end) ? $"{end.Address}" : null;

    private static WindowsEventRecord? TryParse(string xml)
    {
        try
        {
            return WindowsEventRecord.Parse(xml);
        }
        catch (Exception exception) when (exception is XmlException or FormatException)
        {
            return null;
        }
    }
}
