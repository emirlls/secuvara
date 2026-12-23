using System.Xml;
using System.Xml.Linq;

namespace Secuvara.Sensor.Windows;

/// <summary>Finds the folders of the websites that IIS serves.</summary>
internal static class WindowsWebFolders
{
    private const string Configuration = @"%SystemRoot%\System32\inetsrv\config\applicationHost.config";

    public static string[] Find()
    {
        var usual = Environment.ExpandEnvironmentVariables(@"%SystemDrive%\inetpub\wwwroot");
        return [.. Read(Environment.ExpandEnvironmentVariables(Configuration)).Prepend(usual).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    internal static IReadOnlyList<string> Read(string path)
    {
        try
        {
            return
            [
                .. XDocument.Load(path).Descendants("virtualDirectory")
                    .Select(element => element.Attribute("physicalPath")?.Value)
                    .OfType<string>()
                    .Select(Environment.ExpandEnvironmentVariables)
                    // Network folders belong to another machine.
                    .Where(folder => Path.IsPathFullyQualified(folder) && !folder.StartsWith(@"\\", StringComparison.Ordinal))
                    .Select(Path.TrimEndingDirectorySeparator),
            ];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            // Without IIS there is no such file.
            return [];
        }
    }
}
