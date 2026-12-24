using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Detection;

/// <summary>
/// Limits how much the sensors of other machines can make the server save, so that one in the wrong
/// hands cannot fill the disk within an hour. Not safe for concurrent use.
/// </summary>
internal sealed class EventBudget(TimeProvider timeProvider)
{
    /// <summary>Enough for what a machine collected while the server was away.</summary>
    public const int Burst = 50_000;

    public const int PerSecond = 100;

    private readonly Dictionary<long, Account> _accounts = [];

    public bool TrySpend(long sensorId, int events)
    {
        // This machine is in the same hands as the server.
        if (sensorId == JoinedSensor.LocalId)
        {
            return true;
        }

        var left = _accounts.TryGetValue(sensorId, out var account)
            ? Math.Min(Burst, account.Left + (timeProvider.GetElapsedTime(account.At).TotalSeconds * PerSecond))
            : Burst;
        var isEnough = events <= left;

        _accounts[sensorId] = new Account(isEnough ? left - events : left, timeProvider.GetTimestamp());
        return isEnough;
    }

    public void Forget(long sensorId) => _accounts.Remove(sensorId);

    private readonly record struct Account(double Left, long At);
}

/// <summary>A sensor sent more than the server is willing to save. It can try again later.</summary>
public sealed class EventLimitException() : Exception("The sensor sends too many events.");
