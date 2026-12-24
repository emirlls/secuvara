using System.Net;
using Secuvara.Domain.Events;
using Secuvara.Domain.Web;

namespace Secuvara.Domain.Detection;

/// <summary>An exception, prepared for looking at many events.</summary>
internal sealed class ExceptionMatcher(RuleException exception)
{
    private const string WebEvents = "web.";

    private readonly IPNetwork? _source = exception.Source is { } source ? IPNetwork.Parse(source) : null;
    private readonly string? _webTarget = exception.Target is { } target ? UrlText.Decode(target) : null;

    public bool Covers(SecurityEvent securityEvent) =>
        exception.IsActiveAt(securityEvent.OccurredAtUtc)
        && (_source ?? (object?)exception.User ?? exception.Target) is not null
        && CoversSource(securityEvent.SourceIp)
        && CoversUser(securityEvent.User)
        && CoversTarget(securityEvent);

    private bool CoversSource(string? address) =>
        _source is not { } network || (IPAddress.TryParse(address, out var parsed) && network.Contains(parsed));

    private bool CoversUser(string? user)
    {
        if (exception.User is not { } excepted)
        {
            return true;
        }

        // Some logs name the domain and some do not.
        return user is not null && Same(excepted, excepted.Contains('\\') ? user : user[(user.LastIndexOf('\\') + 1)..]);
    }

    private bool CoversTarget(SecurityEvent securityEvent)
    {
        if (exception.Target is not { } target)
        {
            return true;
        }

        return (securityEvent.File ?? securityEvent.Target) is { } actual
            && (securityEvent.Type.StartsWith(WebEvents, StringComparison.Ordinal)
                ? Matches(_webTarget!, UrlText.Decode(actual))
                : Matches(target, actual));
    }

    private static bool Matches(string pattern, string text) => pattern.EndsWith(RuleException.Wildcard)
        ? text.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase) && !LeavesFolder(text)
        : Same(pattern, text);

    // "/images/../../etc/passwd" begins with "/images/", but is somewhere else.
    private static bool LeavesFolder(string path) =>
        path.Split('/', '\\').Any(part => part.StartsWith("..", StringComparison.Ordinal));

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);
}
