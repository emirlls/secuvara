using Secuvara.Application.Access;
using Secuvara.Application.Testing;

namespace Secuvara.Server.Panel.Endpoints;

internal static class SelfTestEndpoints
{
    // Only the command line can start one, see SelfTests.
    public static void MapSelfTests(this IEndpointRouteBuilder api) =>
        api.MapGet("/self-test", GetAsync).Require(Permission.ViewIncidents);

    private static async Task<IResult> GetAsync(SelfTests selfTests, CancellationToken cancellationToken)
    {
        var test = await selfTests.FindLatestAsync(cancellationToken);
        return Results.Ok(new SelfTestResponse(test is null ? null : new SelfTestView(
            test.StartedAtUtc, test.StartedBy, test.Checks)));
    }

    /// <param name="Test">Null when there has never been one.</param>
    private sealed record SelfTestResponse(SelfTestView? Test);

    private sealed record SelfTestView(DateTimeOffset StartedAt, string StartedBy, IReadOnlyList<CheckStatus> Checks);
}
