using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Application.Settings;
using Secuvara.Application.Updates;
using Secuvara.Cli;
using Secuvara.Contracts.Startup;
using Secuvara.Domain.Sensors;
using Secuvara.IntegrationTests.Panel;
using Secuvara.Server;

namespace Secuvara.IntegrationTests.Updates;

/// <summary>The whole server with its command line and panel, against somebody who publishes a new version.</summary>
public sealed class NewVersionTests
{
    [Fact]
    public async Task A_new_version_is_shown_in_the_panel_and_on_the_command_line()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        using var test = new TestEndpoint();
        await using var server = await RunningServer.StartAsync(ServerHost.Create(
            test.Endpoint,
            test.DataDirectory,
            new StartupOptions(new PanelOptions { Port = 0 }, new SensorListenerOptions(), new DeviceListenerOptions()),
            [],
            services => services.AddSingleton<IReleaseSource, Publisher>()));
        using var administrator = await PanelClient.SetUpAdministratorAsync(server);
        var updates = server.GetService<UpdateCheck>();
        var token = TestContext.Current.CancellationToken;

        await updates.RunDueAsync(token);
        Assert.Equal(
            System.Text.Json.JsonValueKind.Null,
            (await administrator.GetAsync("/api/overview")).GetProperty("newVersion").ValueKind);

        var settings = await server.GetService<ISettingsStore>().GetAsync(token);
        Assert.True(await server.GetService<ISettingsStore>().TrySaveAsync(
            settings.Values with { ChecksForUpdates = true }, settings.Version, [], token));
        await updates.RunDueAsync(token);

        var shown = (await administrator.GetAsync("/api/overview")).GetProperty("newVersion");
        Assert.Equal("999.0.0", shown.GetProperty("version").GetString());
        Assert.Equal("https://github.com/emirlls/secuvara/releases/latest", shown.GetProperty("page").GetString());

        using var output = new StringWriter();
        Assert.Equal(ExitCode.Success, await CommandLine.RunAsync(["status"], test.Endpoint, output, output, token));
        Assert.Contains("Version 999.0.0 is available: https://github.com/", output.ToString(), StringComparison.Ordinal);
    }

    private sealed class Publisher : IReleaseSource
    {
        public Task<SoftwareVersion?> FindLatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult(SoftwareVersion.TryParse("999.0.0", out var version) ? version : null);
    }
}
