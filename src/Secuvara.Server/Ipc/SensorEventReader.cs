using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Grpc.Core;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Events;

namespace Secuvara.Server.Ipc;

/// <summary>
/// Checks what the sensor sends. Mistakes of the sensor itself are rejected. Unusual text that an
/// attacker may have chosen is cleaned instead, because rejecting it would block all later events.
/// </summary>
internal static partial class SensorEventReader
{
    private const int MaxEvents = 1000;
    private const int MaxTextLength = 500;
    private const int MaxReferenceLength = 2000;

    public static void ValidateSource(string source)
    {
        if (!SourcePattern().IsMatch(source))
        {
            throw Invalid("The source is not valid.");
        }
    }

    public static IReadOnlyList<SecurityEvent> Read(SendEventsRequest request, DateTimeOffset now)
    {
        ValidateSource(request.Source);

        if (request.Events.Count > MaxEvents)
        {
            throw Invalid($"At most {MaxEvents} events can be sent at once.");
        }

        if (request.Position.Length > MaxReferenceLength)
        {
            throw Invalid("The position is too long.");
        }

        var host = Clean(request.Host);
        return [.. request.Events.Select(message => ReadEvent(message, request.Source, host, now))];
    }

    private static SecurityEvent ReadEvent(Event message, string source, string host, DateTimeOffset now)
    {
        // Loss of visibility is missing on purpose: only the server decides about that.
        if (message.Type is not (
            EventTypes.AuthenticationFailure or EventTypes.AuthenticationSuccess or EventTypes.LogCleared))
        {
            throw Invalid("The event type is not known.");
        }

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
