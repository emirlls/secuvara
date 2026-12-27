using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Events;
using Secuvara.Domain.Web;
using Secuvara.Server.Sensors;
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
    /// <param name="caller">Who sent it.</param>
    /// <param name="trustedProxies">Who may say on whose behalf a web request was sent.</param>
    /// <param name="now">The current time.</param>
    public static IReadOnlyList<SecurityEvent> Read(
        SendEventsRequest request,
        SensorCaller caller,
        IReadOnlyCollection<IPNetwork> trustedProxies,
        DateTimeOffset now)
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

        var origin = new Origin(caller.SensorId, caller.NameOr(request.Host), request.Source, now);

        return
        [
            .. request.Events.SelectMany(message => message.Type switch
            {
                WebRequestType => ReadWebRequest(message, origin, trustedProxies),
                ScriptType => ReadScript(message, origin),
                _ => [ReadEvent(message, origin)],
            }),
        ];
    }

    /// <summary>Returns an event for everything that is remarkable about the request.</summary>
    private static IEnumerable<SecurityEvent> ReadWebRequest(
        Event message, Origin origin, IReadOnlyCollection<IPNetwork> trustedProxies)
    {
        if (message.Web is not { Target.Length: <= MaxTargetLength } web)
        {
            throw Invalid("The web request is not valid.");
        }

        var request = new WebRequest(web.Method, web.Target, web.Status, web.HasUserAgent ? web.UserAgent : null);
        var common = Read(message, origin) with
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
    private static IEnumerable<SecurityEvent> ReadScript(Event message, Origin origin) =>
        message.HasFile && UploadedScript.FindName(message.File) is not null
            ? [Read(message, origin) with { Type = EventTypes.ScriptUploaded }]
            : [];

    private static SecurityEvent ReadEvent(Event message, Origin origin)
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
            or EventTypes.AutorunAdded
            or EventTypes.SshKeyAdded
            or EventTypes.LibraryPreloaded
            or EventTypes.WmiConsumerAdded
            or EventTypes.CredentialsRead
            or EventTypes.ConnectionOpened
            or EventTypes.WebServerShell
            or EventTypes.ThreatFound
            or EventTypes.ProtectionDisabled
            or EventTypes.SuspiciousCommand
            or EventTypes.SuspiciousPowerShell))
        {
            throw Invalid("The event type is not known.");
        }

        return Read(message, origin);
    }

    private static SecurityEvent Read(Event message, Origin origin)
    {
        var occurredAt = ReadTime(message.OccurredAt) ?? throw Invalid("An event has no time.");

        if (message.SourceRef.Length is 0 or > MaxReferenceLength)
        {
            throw Invalid("An event has no valid reference.");
        }

        return new SecurityEvent
        {
            Id = Guid.CreateVersion7(),
            SensorId = origin.SensorId,
            Type = message.Type,
            // A time in the future would keep the incident open until then.
            OccurredAtUtc = occurredAt < origin.Now ? occurredAt : origin.Now,
            ObservedAtUtc = origin.Now,
            Source = origin.Source,
            SourceRef = message.SourceRef,
            Host = origin.Host,
            SourceIp = message.HasSourceIp ? Normalize(message.SourceIp) : null,
            Target = message.HasTarget ? Clean(message.Target) : null,
            File = message.HasFile ? Clean(message.File) : null,
            User = message.HasUser ? Clean(message.User) : null,
            Excerpt = message.HasExcerpt ? Clean(message.Excerpt) : null,
        };
    }

    /// <summary>Returns null when there is no time.</summary>
    public static DateTimeOffset? ReadTime(Timestamp? time)
    {
        try
        {
            return time?.ToDateTimeOffset();
        }
        catch (InvalidOperationException)
        {
            throw Invalid("A time is not valid.");
        }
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

    /// <summary>What all events of a message have in common.</summary>
    private sealed record Origin(long SensorId, string Host, string Source, DateTimeOffset Now);

    [GeneratedRegex(@"\A[a-z]{1,20}/[A-Za-z0-9._-]{1,100}\z")]
    private static partial Regex SourcePattern();
}
