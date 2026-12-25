using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Secuvara.IntegrationTests.Webhooks;

/// <summary>A chat that remembers what was posted to it.</summary>
internal sealed class FakeWebhookServer : IAsyncDisposable
{
    public const string Secret = "secret-token";

    private readonly WebApplication _app;

    private FakeWebhookServer(WebApplication app) => _app = app;

    /// <summary>What to answer.</summary>
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    public ConcurrentQueue<JsonElement> Messages { get; } = [];

    /// <summary>Every request, whether it was accepted or not.</summary>
    public int Requests { get; private set; }

    public string Address => $"{_app.Urls.Single()}/{Secret}";

    public static async Task<FakeWebhookServer> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var server = new FakeWebhookServer(builder.Build());
        server._app.Run(server.AnswerAsync);
        await server._app.StartAsync(TestContext.Current.CancellationToken);
        return server;
    }

    public async Task<JsonElement> WaitForMessageAsync()
    {
        while (Messages.IsEmpty)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        return Messages.First();
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task AnswerAsync(HttpContext context)
    {
        Requests++;

        if (Status == HttpStatusCode.OK && context.Request.Path == $"/{Secret}")
        {
            Messages.Enqueue(await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body));
        }

        // Somebody who follows this would post the message twice.
        context.Response.Headers.Location = Address;
        context.Response.StatusCode = (int)Status;
    }
}
