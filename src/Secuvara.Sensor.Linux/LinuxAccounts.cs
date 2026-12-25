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

    /// <summary>
    /// Returns the home folders of all accounts, also of those that run a service, and what else is in
    /// /home, because some accounts are only known to a directory in the network.
    /// </summary>
    public static IReadOnlyList<string> FindHomes()
    {
        HashSet<string> homes = ["/root"];

        try
        {
            homes.UnionWith(System.IO.File.ReadLines(File)
                .Select(line => line.Split(':'))
                .Where(fields => fields.Length > 5 && fields[5].Length > 1 && fields[5][0] == '/')
                .Select(fields => fields[5].TrimEnd('/')));
            homes.UnionWith(Directory.GetDirectories("/home"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What was found so far is still watched.
        }

        return [.. homes];
    }
}
