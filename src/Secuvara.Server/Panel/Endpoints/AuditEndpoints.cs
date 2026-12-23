using Secuvara.Application.Access;
using Secuvara.Application.Audit;

namespace Secuvara.Server.Panel.Endpoints;

internal static class AuditEndpoints
{
    private const int PageSize = 50;

    public static void MapAudit(this IEndpointRouteBuilder api) =>
        api.MapGet("/audit", async (IAuditLog audit, CancellationToken cancellationToken, long? before = null) =>
            await audit.ListAsync(before, PageSize, cancellationToken)).Require(Permission.ViewAudit);
}
