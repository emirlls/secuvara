using System.Net;
using System.Net.Http.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Users;

namespace Secuvara.IntegrationTests.Panel;

public sealed class SessionTests : PanelTestBase
{
    [Fact]
    public async Task There_is_no_way_in_without_a_setup_code()
    {
        using var client = new PanelClient(Server);

        Assert.Equal("setupRequired", await client.GetStateAsync());
        Assert.Equal("wrongSetupCode", await ErrorAsync(client, "/api/setup", Setup("")));
        Assert.Equal("wrongSetupCode", await ErrorAsync(client, "/api/setup", Setup("AAAAA-AAAAA-AAAAA-AAAAA")));
        Assert.Equal("signInRefused", await ErrorAsync(client, "/api/session", SignIn("admin", "admin")));
    }

    [Fact]
    public async Task A_setup_code_works_once()
    {
        var code = Server.GetService<SetupCodes>().Create();
        using var first = new PanelClient(Server);
        using var second = new PanelClient(Server);

        await first.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/setup", Setup(code));

        Assert.Equal("wrongSetupCode", await ErrorAsync(second, "/api/setup", Setup(code, "other")));
    }

    [Fact]
    public async Task A_mistake_does_not_use_up_the_setup_code()
    {
        var code = Server.GetService<SetupCodes>().Create();
        using var client = new PanelClient(Server);

        Assert.Equal("weakPassword", await ErrorAsync(client, "/api/setup", Setup(code, password: "short")));

        await client.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/setup", Setup(code));
    }

    [Fact]
    public async Task Signing_in_requires_the_second_factor_and_accepts_a_code_once()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var client = new PanelClient(Server);
        using var other = new PanelClient(Server);
        var code = Totp.Create(administrator.MfaSecret!, stepsAhead: 1);

        Assert.Equal("codeRequired", await ErrorAsync(client, "/api/session", SignIn("admin")));
        Assert.Equal("wrongCode", await ErrorAsync(client, "/api/session", SignIn("admin", code: "abcdef")));
        await client.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/session", SignIn("admin", code: code));
        Assert.Equal("signedIn", await client.GetStateAsync());
        Assert.Equal("wrongCode", await ErrorAsync(other, "/api/session", SignIn("admin", code: code)));
    }

    [Fact]
    public async Task A_used_code_is_refused_however_it_is_written()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var client = new PanelClient(Server);
        var used = administrator.UsedMfaCode;
        await client.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Post,
            "/api/session",
            SignIn("admin", code: Totp.Create(administrator.MfaSecret!, stepsAhead: 1)));

        foreach (var code in new[] { used, $"0{used}", $"+{used}" })
        {
            Assert.Equal("wrongCode", await ErrorAsync(client, "/api/session", SignIn("admin", code: code)));
        }
    }

    [Theory]
    [InlineData("/api/session")]
    [InlineData("/api/setup")]
    public async Task Incomplete_requests_are_refused(string path)
    {
        using var client = new PanelClient(Server);

        await client.ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Post, path, new { });
        await client.ExpectAsync(
            HttpStatusCode.BadRequest, HttpMethod.Post, path, new { setupCode = "x", name = (string?)null, password = "x" });
    }

    [Fact]
    public async Task Oversized_requests_are_refused()
    {
        using var client = new PanelClient(Server);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session")
        {
            Content = JsonContent.Create(SignIn(new string('x', 100_000))),
        };

        // Waits for the answer before sending the content. Otherwise, the server may close the
        // connection while the client is still sending, and the answer is lost.
        request.Headers.ExpectContinue = true;

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_lock_the_account()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        using var client = new PanelClient(Server);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("signInRefused", await ErrorAsync(client, "/api/session", SignIn("viewer", "wrong")));
        }

        Assert.Equal("signInRefused", await ErrorAsync(client, "/api/session", SignIn("viewer")));
    }

    [Fact]
    public async Task Attempts_from_one_address_are_limited()
    {
        using var client = new PanelClient(Server);
        List<HttpStatusCode> results = [];

        for (var i = 0; i < 12; i++)
        {
            using var response = await client.SendAsync(HttpMethod.Post, "/api/session", SignIn($"user{i}"));
            results.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, results[0]);
        Assert.Equal(HttpStatusCode.TooManyRequests, results[^1]);
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        using var response = await client.SendAsync(HttpMethod.Delete, "/api/session");

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal("signedOut", await client.GetStateAsync());
    }

    [Fact]
    public async Task Changing_the_role_or_disabling_an_account_ends_its_sessions()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var first = await administrator.CreateUserAsync(Server, "first", UserRole.Analyst);
        using var second = await administrator.CreateUserAsync(Server, "second", UserRole.Analyst);
        Assert.Equal("signedIn", await first.GetStateAsync());

        await administrator.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Put,
            $"/api/users/{await administrator.FindUserIdAsync("first")}/role",
            new { role = "viewer" });
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Put,
            $"/api/users/{await administrator.FindUserIdAsync("second")}/enabled",
            new { isEnabled = false });

        Assert.Equal("signedOut", await first.GetStateAsync());
        Assert.Equal("signedOut", await second.GetStateAsync());
        Assert.Equal("signInRefused", await ErrorAsync(second, "/api/session", SignIn("second")));
    }

    [Fact]
    public async Task Changing_the_password_ends_other_sessions_but_not_this_one()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var here = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        using var elsewhere = new PanelClient(Server);
        await elsewhere.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/session", SignIn("viewer"));

        await here.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Put,
            "/api/account/password",
            new { currentPassword = PanelClient.Password, newPassword = "another long password" });

        Assert.Equal("signedIn", await here.GetStateAsync());
        Assert.Equal("signedOut", await elsewhere.GetStateAsync());
    }

    [Fact]
    public async Task The_last_administrator_cannot_be_removed()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        var path = $"/api/users/{await administrator.FindUserIdAsync("admin")}";

        using var demoted = await administrator.SendAsync(HttpMethod.Put, $"{path}/role", new { role = "viewer" });
        using var disabled = await administrator.SendAsync(HttpMethod.Put, $"{path}/enabled", new { isEnabled = false });

        Assert.Equal("lastAdministrator", await PanelClient.ReadErrorAsync(demoted));
        Assert.Equal("lastAdministrator", await PanelClient.ReadErrorAsync(disabled));
    }

    [Fact]
    public async Task The_audit_log_records_who_did_what_without_secrets()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        await ErrorAsync(viewer, "/api/session", SignIn("my-secret-in-the-wrong-field"));

        var entries = (await administrator.GetAsync("/api/audit")).EnumerateArray()
            .Select(e => (e.GetProperty("actor").GetString(), e.GetProperty("action").GetString(), Text: e.GetRawText()))
            .ToList();

        Assert.Contains(entries, e => e is ("admin", AuditActions.UserCreated, _));
        Assert.Contains(entries, e => e is ("viewer", AuditActions.SignedIn, _));
        Assert.Contains(entries, e => e is ("-", AuditActions.SignInFailed, _));
        Assert.DoesNotContain(entries, e => e.Text.Contains("secret", StringComparison.Ordinal));
        Assert.DoesNotContain(entries, e => e.Text.Contains(PanelClient.Password, StringComparison.Ordinal));
    }

    private static object Setup(string code, string name = "admin", string password = PanelClient.Password) =>
        new { setupCode = code, name, password };

    private static object SignIn(string name, string password = PanelClient.Password, string? code = null) =>
        new { name, password, code };

    private static async Task<string?> ErrorAsync(PanelClient client, string path, object body)
    {
        using var response = await client.SendAsync(HttpMethod.Post, path, body);
        return await PanelClient.ReadErrorAsync(response);
    }
}
