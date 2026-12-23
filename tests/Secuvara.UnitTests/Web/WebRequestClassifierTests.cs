using Secuvara.Domain.Events;
using Secuvara.Domain.Web;

namespace Secuvara.UnitTests.Web;

public sealed class WebRequestClassifierTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/products?id=42&sort=price")]
    [InlineData("/search?q=select+a+union+representative")]
    [InlineData("/search?q=rock+%27n%27+roll+or+jazz")]
    [InlineData("/search?q=O%27Reilly+and+sons")]
    [InlineData("/search?q=how+to+sleep+better")]
    [InlineData("/login?returnUrl=../account")]
    [InlineData("/files/report..final.pdf")]
    [InlineData("/docs/environment")]
    [InlineData("/blog/what-is-.env")]
    [InlineData("/.well-known/security.txt")]
    [InlineData("/caf%C3%A9?x=100%")]
    public void Ordinary_requests_are_unremarkable(string target) => Assert.Empty(Classify(target));

    [Theory]
    [InlineData("/item?id=1%27%20OR%20%271%27=%271")]
    [InlineData("/item?id=1+or+1=1")]
    [InlineData("/item?id=1+UNION+ALL+SELECT+user,password+FROM+users")]
    [InlineData("/item?id=1/**/uNiOn/**/sElEcT/**/1,2")]
    [InlineData("/item?id=1%2527%2520union%2520select%25201")]
    [InlineData("/item?id=1;DROP+TABLE+users")]
    [InlineData("/item?id=1+AND+SLEEP(5)")]
    [InlineData("/item?id=1%27;waitfor+delay+%270:0:5%27--")]
    [InlineData("/item?id=(select+table_name+from+information_schema.tables)")]
    public void Sql_injection_is_recognized(string target) =>
        Assert.Equal([EventTypes.WebInjection], Classify(target));

    [Theory]
    [InlineData("/../../etc/passwd")]
    [InlineData("/static/..%2f..%2f..%2fwindows/win.ini")]
    [InlineData("/static/%252e%252e%252fsecret")]
    [InlineData("/static/..%5c..%5csecret")]
    [InlineData("/static/%c0%ae%c0%ae/secret")]
    [InlineData("/download?file=../../../../var/log/syslog")]
    [InlineData("/download?file=/etc/passwd")]
    [InlineData("/download?file=C:%5CWindows%5Cwin.ini")]
    public void Path_traversal_is_recognized(string target) =>
        Assert.Equal([EventTypes.WebTraversal], Classify(target));

    [Theory]
    [InlineData("/.env")]
    [InlineData("/app/.env.production")]
    [InlineData("/.git/config")]
    [InlineData("/%2egit/HEAD")]
    [InlineData("/.GIT/config?x=1")]
    [InlineData("/.aws/credentials")]
    [InlineData("/wp-config.php.bak")]
    public void Only_a_successful_answer_exposes_a_sensitive_file(string target)
    {
        Assert.Equal([EventTypes.WebExposure], Classify(target, status: 200));
        Assert.Empty(Classify(target, status: 403));
        Assert.Equal([EventTypes.WebMissing], Classify(target, status: 404));
    }

    [Theory]
    [InlineData("sqlmap/1.8#stable (https://sqlmap.org)")]
    [InlineData("Mozilla/5.00 (Nikto/2.5.0)")]
    [InlineData("Mozilla/5.0 (compatible; Nmap Scripting Engine; https://nmap.org/book/nse.html)")]
    [InlineData("gobuster/3.6")]
    public void Scanners_that_introduce_themselves_are_recognized(string userAgent) =>
        Assert.Equal([EventTypes.WebScanner], Classify("/", userAgent: userAgent));

    [Fact]
    public void One_request_can_be_remarkable_in_several_ways() =>
        Assert.Equal(
            [EventTypes.WebScanner, EventTypes.WebMissing, EventTypes.WebInjection],
            Classify("/x?id=1+union+select+1", 404, "sqlmap/1.8"));

    [Fact]
    public void Hostile_input_does_not_slow_down_the_check()
    {
        var target = "/?q=" + string.Concat(Enumerable.Repeat("%2525'or/*", 800));
        var start = TimeProvider.System.GetTimestamp();

        for (var i = 0; i < 100; i++)
        {
            Classify(target);
        }

        Assert.True(TimeProvider.System.GetElapsedTime(start) < TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("/reset?token=abc123&x=1", "GET /reset?token=***&x=*** 200")]
    [InlineData("/unsubscribe?somebody@example.com", "GET /unsubscribe?*** 200")]
    [InlineData("/item", "GET /item 200")]
    [InlineData("/item?", "GET /item? 200")]
    // What was used for the attack is the evidence.
    [InlineData("/item?id=1+union+select+1&session=abc", "GET /item?id=1+union+select+1&session=*** 200")]
    [InlineData("/get?file=../../etc/passwd&user=a", "GET /get?file=../../etc/passwd&user=*** 200")]
    public void Values_in_addresses_are_not_kept_unless_they_are_the_attack(string target, string expected) =>
        Assert.Contains(expected, Request(target).Describe(), StringComparison.Ordinal);

    private static IEnumerable<string> Classify(string target, int status = 200, string? userAgent = "Mozilla/5.0") =>
        WebRequestClassifier.Classify(Request(target, status, userAgent));

    private static WebRequest Request(string target, int status = 200, string? userAgent = "Mozilla/5.0") =>
        new("GET", target, status, userAgent);
}
