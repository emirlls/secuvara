using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Secuvara.IntegrationTests.Threats;

/// <summary>Publishes a list of addresses.</summary>
internal sealed class FakeListServer : IAsyncDisposable
{
    public const string Key = "secret-key";

    private readonly WebApplication _app;

    private FakeListServer(WebApplication app) => _app = app;

    public string Content { get; set; } = "# List\n203.0.113.0/24\n192.168.0.0/16\n";

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>What the last visitor said about itself.</summary>
    public string? LastUserAgent { get; private set; }

    public string Address => $"{_app.Urls.Single()}/list.txt?key={Key}";

    public static async Task<FakeListServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var server = new FakeListServer(builder.Build());
        server._app.Run(context =>
        {
            server.LastUserAgent = context.Request.Headers.UserAgent;
            context.Response.StatusCode = (int)server.Status;
            context.Response.Headers.Location = "/elsewhere";
            return context.Response.WriteAsync(server.Content);
        });
        await server._app.StartAsync(TestContext.Current.CancellationToken);
        return server;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
