using Google.Protobuf.WellKnownTypes;
using Secuvara.Application.Detection;
using Secuvara.Contracts.Ipc.V1;
using Model = Secuvara.Domain.Detection;

namespace Secuvara.Server.Ipc;

internal static class RuleMapping
{
    public static Rule ToMessage(RuleStatus status, string title) => new()
    {
        Id = status.Rule.Id,
        Title = title,
        Severity = MessageMapping.ToMessage(status.Rule.Severity),
        IsEnabled = status.IsEnabled,
        Threshold = ToMessage(status.Threshold),
        OriginalThreshold = ToMessage(status.Rule.Condition.Threshold),
        Exceptions = status.Exceptions,
    };

    public static RuleException ToMessage(Model.RuleException exception, DateTimeOffset now)
    {
        var message = new RuleException
        {
            Id = exception.Id,
            RuleId = exception.RuleId,
            Reason = exception.Reason,
            CreatedBy = exception.CreatedBy,
            CreatedAt = exception.CreatedAtUtc.ToTimestamp(),
            ExpiresAt = exception.ExpiresAtUtc?.ToTimestamp(),
            IsActive = exception.IsActiveAt(now),
        };

        if (exception.Source is not null)
        {
            message.Source = exception.Source;
        }

        if (exception.User is not null)
        {
            message.User = exception.User;
        }

        if (exception.Target is not null)
        {
            message.Target = exception.Target;
        }

        return message;
    }

    public static ExceptionValues ToValues(RuleException exception) => new(
        exception.RuleId,
        exception.HasSource ? exception.Source : null,
        exception.HasUser ? exception.User : null,
        exception.HasTarget ? exception.Target : null,
        exception.Reason,
        exception.ExpiresAt?.ToDateTimeOffset());

    public static Model.RuleThreshold? ToThreshold(RuleThreshold? message) =>
        message is null ? null : new(message.Count, message.Minutes);

    /// <summary>Says why something was refused. Something that does not exist has a status of its own.</summary>
    public static RuleError ToMessage(RuleChange change) => change switch
    {
        RuleChange.Saved => RuleError.None,
        RuleChange.NoThreshold => RuleError.NoThreshold,
        RuleChange.InvalidThreshold => RuleError.InvalidThreshold,
        RuleChange.NothingExcepted => RuleError.NothingExcepted,
        RuleChange.InvalidSource => RuleError.InvalidSource,
        RuleChange.InvalidTarget => RuleError.InvalidTarget,
        RuleChange.NoReason => RuleError.NoReason,
        RuleChange.AlreadyExpired => RuleError.AlreadyExpired,
        RuleChange.TooManyExceptions => RuleError.TooManyExceptions,
        _ => RuleError.Unspecified,
    };

    private static RuleThreshold? ToMessage(Model.RuleThreshold? threshold) =>
        threshold is null ? null : new() { Count = threshold.Count, Minutes = threshold.Minutes };
}
