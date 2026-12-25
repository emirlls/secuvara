using Secuvara.Contracts.Remote;

namespace Secuvara.Contracts.Startup;

/// <summary>
/// Whether an administrator of this machine allowed its sensor to block addresses in the firewall.
/// It is decided here and not on the server, so that a server in the wrong hands cannot turn it on.
/// </summary>
public static class BlockingConsent
{
    private const string FileName = "blocking-allowed";

    /// <summary>Next to the startup file, because only administrators may write there.</summary>
    public static string FindPath() => Path.Combine(Path.GetDirectoryName(StartupFileLocation.Find())!, FileName);

    public static bool IsGiven(string path) => File.Exists(path) && StartupFileLocation.IsTrusted(path);

    public static void Give(string path) => ServerConnection.CreateFile(path).Dispose();

    public static void Withdraw(string path) => File.Delete(path);
}
