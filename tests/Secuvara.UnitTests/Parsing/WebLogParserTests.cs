using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Parsing;

public sealed class WebLogParserTests
{
    private const string IisFields =
        "#Fields: date time s-ip cs-method cs-uri-stem cs-uri-query s-port cs-username c-ip cs(User-Agent) cs(Referer) sc-status sc-substatus sc-win32-status time-taken";

    [Fact]
    public void Reads_the_combined_format_of_nginx_and_apache()
    {
        var request = Combined(
            """203.0.113.7 - alice [23/Dec/2026:14:00:05 +0300] "GET /a?b=1 HTTP/1.1" 404 153 "-" "Mozilla/5.0 (X11)" """)!;

        Assert.Equal(new DateTimeOffset(2026, 12, 23, 11, 0, 5, TimeSpan.Zero), request.OccurredAtUtc);
        Assert.Equal("203.0.113.7", request.SourceIp);
        Assert.Equal("ref", request.SourceRef);
        Assert.Equal(new CollectedWebRequest("GET", "/a?b=1", 404, "Mozilla/5.0 (X11)", null), request.Web);
    }

    [Fact]
    public void Reads_the_common_format_without_a_browser() =>
        Assert.Equal(
            new CollectedWebRequest("GET", "/", 200, null, null),
            Combined("""::1 - - [23/Dec/2026:14:00:05 +0000] "GET / HTTP/1.1" 200 153""")!.Web);

    [Fact]
    public void Reads_the_forwarded_address_that_nginx_appends() =>
        Assert.Equal(
            "198.51.100.1, 10.0.0.2",
            Combined("""10.0.0.1 - - [23/Dec/2026:14:00:05 +0000] "GET / HTTP/1.1" 200 1 "-" "curl" "198.51.100.1, 10.0.0.2" """)!
                .Web!.ForwardedFor);

    [Fact]
    public void Reads_the_format_of_apache_with_a_virtual_host() =>
        Assert.Equal(
            "203.0.113.7",
            Combined("""shop.example:443 203.0.113.7 - - [23/Dec/2026:14:00:05 +0000] "GET / HTTP/1.1" 200 1 "-" "curl" """)!.SourceIp);

    [Fact]
    public void Undoes_the_escaping_of_nginx_and_apache()
    {
        Assert.Equal("/?q=\"é", Combined("""1.2.3.4 - - [23/Dec/2026:14:00:05 +0000] "GET /?q=\x22\xC3\xA9 HTTP/1.1" 200 1""")!.Web!.Target);
        Assert.Equal("/?q=\"\\", Combined("""1.2.3.4 - - [23/Dec/2026:14:00:05 +0000] "GET /?q=\"\\ HTTP/1.1" 200 1""")!.Web!.Target);
    }

    [Fact]
    public void A_user_name_cannot_imitate_another_request()
    {
        var request = Combined(
            """203.0.113.7 - x [01/Jan/2020:00:00:00 +0000] \x22GET /fake HTTP/1.1\x22 200 1 [23/Dec/2026:14:00:05 +0000] "GET /real HTTP/1.1" 401 1 "-" "curl" """)!;

        Assert.Equal("/real", request.Web!.Target);
        Assert.Equal(2026, request.OccurredAtUtc.Year);
    }

    [Theory]
    [InlineData("""203.0.113.7 - - [23/Dec/2026:14:00:05 +0000] "\x16\x03\x01" 400 157 "-" "-" """)]
    [InlineData("""203.0.113.7 - - [23/Dec/2026:14:00:05 +0000] "" 400 0 "-" "-" """)]
    public void Requests_that_are_not_http_are_still_read(string line) =>
        Assert.Equal(400, Combined(line)!.Web!.Status);

    [Theory]
    [InlineData("")]
    [InlineData("{\"json\": true}")]
    [InlineData("""203.0.113.7 - - [99/Dec/2026:14:00:05 +0000] "GET / HTTP/1.1" 200 1""")]
    [InlineData("""203.0.113.7 - - [23/Dec/2026:14:00:05 +0000] "GET / HTTP/1.1" abc 1""")]
    public void Other_lines_are_not_requests(string line) => Assert.Null(Combined(line));

    [Fact]
    public void Reads_the_format_of_iis()
    {
        var parser = new IisLogParser();
        Assert.True(parser.ReadHeader(IisFields));

        var request = parser.Parse(
            "2026-12-23 11:00:05 192.0.2.1 GET /a%20b id=1'+or+1=1 443 - 203.0.113.7 Mozilla/5.0+(Windows+NT) - 404 0 2 15", "ref")!;

        Assert.Equal(new DateTimeOffset(2026, 12, 23, 11, 0, 5, TimeSpan.Zero), request.OccurredAtUtc);
        Assert.Equal("203.0.113.7", request.SourceIp);
        Assert.Equal(new CollectedWebRequest("GET", "/a%20b?id=1'+or+1=1", 404, "Mozilla/5.0 (Windows NT)", null), request.Web);
    }

    [Fact]
    public void Follows_the_fields_that_iis_announces()
    {
        var parser = new IisLogParser();
        parser.ReadHeader(IisFields);
        parser.ReadHeader("#Fields: date time c-ip cs-method cs-uri-stem sc-status X-Forwarded-For");

        var request = parser.Parse("2026-12-23 11:00:05 10.0.0.1 GET / 200 198.51.100.1,+10.0.0.2", "ref")!;

        Assert.Equal("10.0.0.1", request.SourceIp);
        Assert.Equal(new CollectedWebRequest("GET", "/", 200, null, "198.51.100.1, 10.0.0.2"), request.Web);
    }

    [Theory]
    [InlineData("#Software: Microsoft Internet Information Services 10.0")]
    [InlineData("2026-12-23 11:00:05 too short")]
    public void Other_lines_of_iis_are_not_requests(string line)
    {
        var parser = new IisLogParser();
        parser.ReadHeader(IisFields);

        Assert.Null(parser.Parse(line, "ref"));
    }

    [Fact]
    public void Nothing_can_be_read_before_iis_announced_the_fields() =>
        Assert.Null(new IisLogParser().Parse("2026-12-23 11:00:05 192.0.2.1 GET / - 80 - 203.0.113.7 - - 200 0 0 1", "ref"));

    private static CollectedEvent? Combined(string line) => new CombinedLogParser().Parse(line, "ref");
}
