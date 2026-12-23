using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Grpc.Core;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Events;
using Secuvara.Domain.Web;
using WebRequest = Secuvara.Domain.Web.WebRequest;

namespace Secuvara.Server.Ipc;

/// <summary>
/// Checks what the sensor sends. Mistakes of the sensor itself are rejected. Unusual text that an
/// attacker may have chosen is cleaned instead, because rejecting it would block all later events.
/// </summary>
internal static partial class SensorEventReader
{
    private const int MaxEvents = 1000;
    private const int MaxTextLength = 500;
    private const int MaxTargetLength = 8000;
    private const int MaxReferenceLength = 2000;

    // Contains how far each of up to 300 files was read.
    private const int MaxPositionLength = 20_000;

    private const string WebRequestType = "http.request";
    private const string ScriptType = "file.script";

    public static void ValidateSource(string source)
    {
        if (!SourcePattern().IsMatch(source))
        {
            throw Invalid("The source is not valid.");
        }
    }

    /// <param name="request">What the sensor sent.</param>
    /// <param name="trustedProxies">Who may say on whose behalf a web request was sent.</param>
    /// <param name="now">The current time.</param>
    public static IReadOnlyList<SecurityEvent> Read(
        SendEventsRequest request, IReadOnlyCollection<IPNetwork> trustedProxies, DateTimeOffset now)
    {
        ValidateSource(request.Source);

        if (request.Events.Count > MaxEvents)
        {
            throw Invalid($"At most {MaxEvents} events can be sent at once.");
        }

        if (request.Position.Length > MaxPositionLength)
        {
            throw Invalid("The position is too long.");
        }

        var host = Clean(request.Host);
        return
        [
            .. request.Events.SelectMany(message => message.Type switch
            {
                WebRequestType => ReadWebRequest(message, request.Source, host, trustedProxies, now),
                ScriptType => ReadScript(message, request.Source, host, now),
                _ => [ReadEvent(message, request.Source, host, now)],
            }),
        ];
    }

    /// <summary>Returns an event for everything that is remarkable about the request.</summary>
    private static IEnumerable<SecurityEvent> ReadWebRequest(
        Event message,
        string source,
        string host,
        IReadOnlyCollection<IPNetwork> trustedProxies,
        DateTimeOffset now)
    {
        if (message.Web is not { Target.Length: <= MaxTargetLength } web)
        {
            throw Invalid("The web request is not valid.");
        }

        var request = new WebRequest(web.Method, web.Target, web.Status, web.HasUserAgent ? web.UserAgent : null);
        var common = Read(message, source, host, now) with
        {
            SourceIp = ClientAddress.Resolve(
                message.HasSourceIp ? message.SourceIp : null,
                web.HasForwardedFor ? web.ForwardedFor : null,
                trustedProxies),
            Target = Clean(request.Path),
            Excerpt = Clean(request.Describe()),
        };

        return WebRequestClassifier.Classify(request).Select(type => common with
        {
            Id = Guid.CreateVersion7(),
            Type = type,
            File = type == EventTypes.WebUploadedScript ? Clean(request.DecodedPath) : null,
            SourceRef = $"{message.SourceRef}#{type}",
        });
    }

    /// <summary>Returns nothing for scripts outside of upload folders. Every update of a website adds some.</summary>
    private static IEnumerable<SecurityEvent> ReadScript(
        Event message, string source, string host, DateTimeOffset now) =>
        message.HasFile && UploadedScript.FindName(message.File) is not null
            ? [Read(message, source, host, now) with { Type = EventTypes.ScriptUploaded }]
            : [];

    private static SecurityEvent ReadEvent(Event message, string source, string host, DateTimeOffset now)
    {
        // The sensor only reports facts. What they mean, such as a loss of visibility, is up to the server.
        if (message.Type is not (
            EventTypes.AuthenticationFailure
            or EventTypes.AuthenticationSuccess
            or EventTypes.LogCleared
            or EventTypes.ConnectionBlocked
            or EventTypes.AdministratorAdded
            or EventTypes.ServiceAdded
            or EventTypes.TaskAdded
            or EventTypes.WebServerShell))
        {
            throw Invalid("The event type is not known.");
        }

        return Read(message, source, host, now);
    }

    private static SecurityEvent Read(Event message, string source, string host, DateTimeOffset now)
    {
        if (message.OccurredAt is null)
        {
            throw Invalid("An event has no time.");
        }

        if (message.SourceRef.Length is 0 or > MaxReferenceLength)
        {
            throw Invalid("An event has no valid reference.");
        }

        return new SecurityEvent
        {
            Id = Guid.CreateVersion7(),
            Type = message.Type,
            OccurredAtUtc = message.OccurredAt.ToDateTimeOffset(),
            ObservedAtUtc = now,
            Source = source,
            SourceRef = message.SourceRef,
            Host = host,
            SourceIp = message.HasSourceIp ? Normalize(message.SourceIp) : null,
            Target = message.HasTarget ? Clean(message.Target) : null,
            File = message.HasFile ? Clean(message.File) : null,
            User = message.HasUser ? Clean(message.User) : null,
            Excerpt = message.HasExcerpt ? Clean(message.Excerpt) : null,
        };
    }

    // One address must not count as several because it is written differently.
    private static string? Normalize(string address)
    {
        if (!IPAddress.TryParse(address, out var parsed))
        {
            return null;
        }

        return (parsed.IsIPv4MappedToIPv6 ? parsed.MapToIPv4() : parsed).ToString();
    }

    /// <summary>Shortens text and replaces characters that could harm a terminal.</summary>
    public static string Clean(string text)
    {
        var result = new StringBuilder(Math.Min(text.Length, MaxTextLength));

        foreach (var rune in text.EnumerateRunes())
        {
            if (result.Length >= MaxTextLength)
            {
                break;
            }

            result.Append((IsHarmless(rune) ? rune : Rune.ReplacementChar).ToString());
        }

        return result.ToString();
    }

    // Control characters can rewrite a terminal, format characters can reverse the reading order.
    private static bool IsHarmless(Rune rune) => Rune.GetUnicodeCategory(rune) is not (
        UnicodeCategory.Control
        or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator
        or UnicodeCategory.ParagraphSeparator);

    private static RpcException Invalid(string message) => new(new Status(StatusCode.InvalidArgument, message));

    [GeneratedRegex(@"\A[a-z]{1,20}/[A-Za-z0-9._-]{1,100}\z")]
    private static partial Regex SourcePattern();
}
