using System.Runtime.Versioning;
using System.Security.Principal;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Sources;
using Secuvara.Sensor.Windows;

namespace Secuvara.IntegrationTests.Windows;

[SupportedOSPlatform("windows")]
public sealed class WindowsFactsTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    public static bool IsAdministrator => OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess;

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void Accounts_of_people_have_a_name_and_those_of_Windows_do_not_count()
    {
        using var identity = WindowsIdentity.GetCurrent();

        Assert.Equal(identity.Name, WindowsAccounts.FindPerson(identity.User!.Value), ignoreCase: true);
        Assert.Null(WindowsAccounts.FindPerson("S-1-5-18"));
        Assert.Null(WindowsAccounts.FindPerson("S-1-5-32-544"));
        Assert.Null(WindowsAccounts.FindName("S-1-5-21-1-2-3-4"));
        Assert.Null(WindowsAccounts.FindName("nonsense"));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void The_age_of_a_file_is_known()
    {
        var path = Path.GetTempFileName();

        try
        {
            var age = DateTimeOffset.UtcNow - new WindowsFileFacts().Read(path).AddedAtUtc;
            Assert.InRange(age.Duration(), TimeSpan.Zero, TimeSpan.FromMinutes(1));
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Throws<FileNotFoundException>(() => new WindowsFileFacts().Read(path));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void The_folders_of_websites_are_found()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, """
            <configuration><system.applicationHost><sites><site name="Shop"><application path="/">
              <virtualDirectory path="/" physicalPath="%SystemDrive%\Sites\Shop\" />
              <virtualDirectory path="/share" physicalPath="\\files\share" />
            </application></site></sites></system.applicationHost></configuration>
            """);

        try
        {
            Assert.Equal(
                [Environment.ExpandEnvironmentVariables(@"%SystemDrive%\Sites\Shop")], WindowsWebFolders.Read(path));
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Empty(WindowsWebFolders.Read(path));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void The_state_of_the_firewall_log_is_known()
    {
        Assert.Contains(WindowsFirewall.FindState(), new[] { SourceState.Working, SourceState.TurnedOff });
        Assert.Contains(WindowsFirewall.LogPaths, path => path.EndsWith("pfirewall.log", StringComparison.OrdinalIgnoreCase));
    }

    [Fact(SkipUnless = nameof(IsAdministrator), Skip = "Windows administrators only")]
    public void The_state_of_the_process_log_is_known() =>
        Assert.Contains(AuditPolicy.FindProcessCreation(), new[] { SourceState.Working, SourceState.TurnedOff });

    // Without rights the answer must be an honest one, too.
    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public void The_question_for_the_process_log_never_fails_in_an_unknown_way()
    {
        if (Record.Exception(() => AuditPolicy.FindProcessCreation()) is { } exception)
        {
            Assert.Equal(SourceState.PermissionDenied, Assert.IsType<LogSourceException>(exception).State);
        }
    }
}
