using System.Net;
using Secuvara.Infrastructure.Updates;
using Secuvara.IntegrationTests.Threats;

namespace Secuvara.IntegrationTests.Updates;

public sealed class GitHubReleaseSourceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_tag_of_the_newest_release_is_its_version()
    {
        await using var publisher = await FakeListServer.StartAsync();
        publisher.Content = """{ "name": "Secuvara 1.2.3", "tag_name": "v1.2.3" }""";
        using var source = new GitHubReleaseSource(new Uri(publisher.Address));

        Assert.Equal("1.2.3", (await source.FindLatestAsync(Token))?.ToString());
        Assert.Equal("Secuvara", publisher.LastUserAgent);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "<html>Sign in</html>")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{ "tag_name": 5 }""")]
    [InlineData(HttpStatusCode.OK, """{ "tag_name": "<script>" }""")]
    [InlineData(HttpStatusCode.NotFound, """{ "tag_name": "v1.2.3" }""")]
    [InlineData(HttpStatusCode.Found, """{ "tag_name": "v1.2.3" }""")]
    public async Task Any_other_answer_is_none(HttpStatusCode status, string content)
    {
        await using var publisher = await FakeListServer.StartAsync();
        (publisher.Status, publisher.Content) = (status, content);
        using var source = new GitHubReleaseSource(new Uri(publisher.Address));

        Assert.Null(await source.FindLatestAsync(Token));
    }

    [Fact]
    public async Task A_missing_connection_is_no_answer()
    {
        var publisher = await FakeListServer.StartAsync();
        var address = new Uri(publisher.Address);
        await publisher.DisposeAsync();
        using var source = new GitHubReleaseSource(address);

        Assert.Null(await source.FindLatestAsync(Token));
    }
}
