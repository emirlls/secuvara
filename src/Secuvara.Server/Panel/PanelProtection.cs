using Microsoft.AspNetCore.Http.Features;

namespace Secuvara.Server.Panel;

/// <summary>Protects browsers that use the panel against hostile websites and hostile log content.</summary>
internal sealed class PanelProtection(RequestDelegate next)
{
    public const string RequiredHeader = "X-Secuvara-Panel";

    private const int MaxRequestBytes = 64 * 1024;

    private const string ContentPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; "
        + "connect-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";

        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            return next(context);
        }

        headers.CacheControl = "no-store";

        // Not a limit of the whole server, because sensors send larger messages.
        context.Features.GetRequiredFeature<IHttpMaxRequestBodySizeFeature>().MaxRequestBodySize = MaxRequestBytes;

        // Other websites cannot add a header without asking first, which is never allowed. The
        // cookie alone would not be enough: every port of this machine counts as the same site.
        if (!HttpMethods.IsGet(context.Request.Method) && !context.Request.Headers.ContainsKey(RequiredHeader))
        {
            return Results.Json(new ApiError("missingHeader"), statusCode: StatusCodes.Status400BadRequest)
                .ExecuteAsync(context);
        }

        return next(context);
    }
}
