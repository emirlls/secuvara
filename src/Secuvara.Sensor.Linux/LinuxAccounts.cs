namespace Secuvara.Sensor.Linux;

internal static class LinuxAccounts
{
    private const string File = "/etc/passwd";

    /// <summary>Returns null for numbers without a local account, also for "nobody logged in".</summary>
    public static string? FindName(string id)
    {
        try
        {
            // anna:x:1000:1000:Anna:/home/anna:/bin/bash
            return System.IO.File.ReadLines(File)
                .Select(line => line.Split(':'))
                .FirstOrDefault(fields => fields.Length > 2 && fields[2] == id)?[0];
        }
        catch (IOException)
        {
            return null;
        }
    }
}
