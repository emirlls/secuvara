using Secuvara.Contracts.Startup;
using Secuvara.Sensor;

namespace Secuvara.UnitTests.Parsing;

public sealed class SensorOptionsTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Reads_where_the_web_logs_are()
    {
        var log = OperatingSystem.IsWindows() ? @"D:\\sites\\*\\access.log" : "/srv/*/access.log";
        File.WriteAllText(_path, $$"""{ "panel": { "port": 1 }, "sensor": { "webLogs": { "nginx": ["{{log}}"] } } }""");

        var logs = StartupFile.LoadSensor(_path).WebLogs;

        Assert.Single(logs.Nginx!);
        Assert.Null(logs.Apache);
    }

    [Fact]
    public void Reads_where_the_websites_are()
    {
        var folder = OperatingSystem.IsWindows() ? @"D:\\sites\\shop" : "/home/shop/public";
        File.WriteAllText(_path, $$"""{ "sensor": { "webFolders": ["{{folder}}"] } }""");

        Assert.Single(StartupFile.LoadSensor(_path).WebFolders!);
    }

    [Fact]
    public void Works_without_a_file() => Assert.Null(StartupFile.LoadSensor(_path + ".missing").WebLogs.Iis);

    [Theory]
    [InlineData("{")]
    [InlineData("""{ "sensor": { "weblog": {} } }""")]
    [InlineData("""{ "sensor": { "webLogs": { "nginx": ["access.log"] } } }""")]
    [InlineData("""{ "sensor": { "webLogs": { "nginx": [""] } } }""")]
    [InlineData("""{ "sensor": { "webFolders": ["shop/public"] } }""")]
    public void Refuses_a_file_with_a_mistake(string content)
    {
        File.WriteAllText(_path, content);

        Assert.Throws<InvalidStartupFileException>(() => StartupFile.LoadSensor(_path));
    }
}
