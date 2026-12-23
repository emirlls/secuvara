using System.Security.AccessControl;
using System.Security.Principal;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Windows;

internal sealed class WindowsFileFacts : IFileFacts
{
    public FileFacts Read(string path)
    {
        var file = new FileInfo(path);

        if (!file.Exists)
        {
            throw new FileNotFoundException("The file is gone.", path);
        }

        return new FileFacts(new DateTimeOffset(file.CreationTimeUtc), FindOwner(file));
    }

    private static string? FindOwner(FileInfo file)
    {
        try
        {
            return WindowsAccounts.FindPerson(
                file.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)));
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
