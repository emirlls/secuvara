using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Users;
using Secuvara.Server.Panel;

namespace Secuvara.IntegrationTests.Panel;

/// <summary>A browser with its own cookies.</summary>
internal sealed class PanelClient : IDisposable
{
    public const string Password = "correct horse battery";

    private readonly HttpClient _http;

    public PanelClient(RunningServer server, HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { CookieContainer = new CookieContainer() })
        {
            BaseAddress = server.PanelAddress,
        };
        _http.DefaultRequestHeaders.Add(PanelProtection.RequiredHeader, "1");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The secret of the second factor, once it is set up.</summary>
    public string? MfaSecret { get; private set; }

    /// <summary>The code that confirmed the second factor, which must not work again.</summary>
    public string? UsedMfaCode { get; private set; }

    /// <summary>Creates the first administrator, with a second factor, and signs in.</summary>
    public static async Task<PanelClient> SetUpAdministratorAsync(RunningServer server, string name = "admin")
    {
        var client = new PanelClient(server);
        var code = server.GetService<SetupCodes>().Create();
        await client.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, "/api/setup", new { setupCode = code, name, password = Password });
        await client.SetUpMfaAsync();
        return client;
    }

    public async Task SetUpMfaAsync()
    {
        var response = await SendAsync(HttpMethod.Post, "/api/account/mfa", new { password = Password });
        MfaSecret = (await ReadAsync(response)).GetProperty("secret").GetString()!;
        UsedMfaCode = Totp.Create(MfaSecret);
        await ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Put, "/api/account/mfa", new { code = UsedMfaCode });
    }

    /// <summary>Creates a user as this administrator and returns the user's own browser.</summary>
    public async Task<PanelClient> CreateUserAsync(RunningServer server, string name, UserRole role)
    {
        await ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, "/api/users", new { name, password = Password, role = $"{role}" });
        var client = new PanelClient(server);
        await client.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/session", new { name, password = Password });
        return client;
    }

    public async Task<Guid> FindUserIdAsync(string name) =>
        (await GetAsync("/api/users")).EnumerateArray()
            .Single(user => user.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null) =>
        _http.SendAsync(
            new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) }, Token);

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request) => _http.SendAsync(request, Token);

    public async Task ExpectAsync(HttpStatusCode expected, HttpMethod method, string path, object? body = null)
    {
        using var response = await SendAsync(method, path, body);
        Assert.Equal(expected, response.StatusCode);
    }

    public async Task ChangeSettingsAsync(Dictionary<string, string> values)
    {
        var version = (await GetAsync("/api/settings")).GetProperty("version").GetInt32();
        await ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Put, "/api/settings", new { version, values });
    }

    public async Task<JsonElement> GetAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync(response);
    }

    public async Task<string> GetStateAsync() => (await GetAsync("/api/session")).GetProperty("state").GetString()!;

    public static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    public static async Task<string?> ReadErrorAsync(HttpResponseMessage response) =>
        (await ReadAsync(response)).GetProperty("error").GetString();

    public void Dispose() => _http.Dispose();
}
