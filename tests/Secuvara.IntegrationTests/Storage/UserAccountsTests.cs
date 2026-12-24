using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Access;
using Secuvara.Application.Users;
using Secuvara.Infrastructure;

namespace Secuvara.IntegrationTests.Storage;

public sealed class UserAccountsTests : IAsyncLifetime
{
    private const string Password = "correct horse battery";

    private readonly string _directory = Directory.CreateTempSubdirectory("scv-").FullName;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(_time)
            .AddInfrastructure(_directory)
            .BuildServiceProvider();
        await _services.PrepareDatabaseAsync(TestContext.Current.CancellationToken);

        await using var scope = _services.CreateAsyncScope();
        Assert.Equal(
            UserError.None,
            await scope.ServiceProvider.GetRequiredService<IUserAccounts>().CreateAsync("anna", Password, UserRole.Viewer));
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Every_further_failure_locks_for_longer()
    {
        await FailAsync(5);
        await CheckLockAsync(TimeSpan.FromMinutes(1));

        await FailAsync(1);
        await CheckLockAsync(TimeSpan.FromMinutes(2));

        await FailAsync(1);
        await CheckLockAsync(TimeSpan.FromMinutes(4));

        Assert.True(await TryAsync(Password));
    }

    [Fact]
    public async Task Attempts_during_the_delay_do_not_make_it_longer()
    {
        await FailAsync(5);
        await FailAsync(5);
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.True(await TryAsync(Password));
    }

    [Fact]
    public async Task A_success_starts_the_count_again()
    {
        await FailAsync(5);
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.True(await TryAsync(Password));

        await FailAsync(4);

        Assert.True(await TryAsync(Password));
    }

    [Fact]
    public async Task Old_failures_are_forgotten()
    {
        await FailAsync(5);
        _time.Advance(TimeSpan.FromDays(2));

        await FailAsync(1);

        Assert.True(await TryAsync(Password));
    }

    /// <summary>Checks that the account is locked until the delay ends, and moves the clock there.</summary>
    private async Task CheckLockAsync(TimeSpan delay)
    {
        _time.Advance(delay - TimeSpan.FromSeconds(1));
        Assert.False(await TryAsync(Password));
        _time.Advance(TimeSpan.FromSeconds(1));
    }

    private async Task FailAsync(int count)
    {
        for (var i = 0; i < count; i++)
        {
            Assert.False(await TryAsync("wrong"));
        }
    }

    // Every request has a scope of its own.
    private async Task<bool> TryAsync(string password)
    {
        await using var scope = _services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccounts>();
        return await accounts.CheckPasswordAsync(await accounts.FindByNameAsync("anna"), password);
    }
}
