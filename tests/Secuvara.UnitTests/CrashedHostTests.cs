using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Secuvara.Contracts.Startup;

namespace Secuvara.UnitTests;

public sealed class CrashedHostTests
{
    private readonly List<string> _order = [];

    [Fact]
    public async Task A_crash_ends_the_program_with_an_error_before_the_system_hears_of_a_normal_stop()
    {
        using var host = Create(() => throw new InvalidOperationException("crash"));

        await host.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["work stopped", "exit 1", "system told"], _order);
    }

    [Fact]
    public async Task A_program_that_somebody_stops_did_not_fail()
    {
        using var host = Create(() => { });

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["work stopped", "system told"], _order);
    }

    private IHost Create(Action work)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Services.AddSingleton<IHostLifetime>(new Lifetime(_order));
        builder.Services.AddHostedService(_ => new Worker(work, _order));
        var host = builder.Build();
        host.FailAfterCrash(code => _order.Add($"exit {code}"));
        return host;
    }

    private sealed class Worker(Action work, List<string> order) : BackgroundService
    {
        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            await base.StopAsync(cancellationToken);
            order.Add("work stopped");
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();
            work();
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
    }

    /// <summary>Stands for systemd or the service manager of Windows.</summary>
    private sealed class Lifetime(List<string> order) : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
        {
            order.Add("system told");
            return Task.CompletedTask;
        }
    }
}
