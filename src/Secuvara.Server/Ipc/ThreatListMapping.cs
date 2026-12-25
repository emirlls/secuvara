using System.Diagnostics;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Application.Threats;
using Stored = Secuvara.Domain.Detection;
using V1 = Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

/// <summary>Translates messages about threat lists.</summary>
internal static class ThreatListMapping
{
    public static V1.ThreatList ToMessage(Stored.ThreatList list) => new()
    {
        Name = list.Name,
        Address = ThreatListAdministration.ToPublicAddress(list),
        Entries = list.Entries,
        UpdatedAt = list.UpdatedAtUtc?.ToTimestamp(),
        Failure = list.Failure switch
        {
            null => V1.ThreatListFailureCode.Unspecified,
            Stored.ThreatListFailureCode.Unreachable => V1.ThreatListFailureCode.Unreachable,
            Stored.ThreatListFailureCode.CertificateRefused => V1.ThreatListFailureCode.CertificateRefused,
            Stored.ThreatListFailureCode.Refused => V1.ThreatListFailureCode.Refused,
            Stored.ThreatListFailureCode.TooLarge => V1.ThreatListFailureCode.TooLarge,
            Stored.ThreatListFailureCode.NotAList => V1.ThreatListFailureCode.NotAList,
            _ => throw new UnreachableException(),
        },
        FailureDetail = list.FailureDetail ?? string.Empty,
    };

    public static V1.SaveThreatListReply ToMessage(ThreatListChange change) => new()
    {
        Result = change.Error switch
        {
            ThreatListError.None => V1.SaveThreatListResult.Saved,
            ThreatListError.InvalidName => V1.SaveThreatListResult.InvalidName,
            ThreatListError.InvalidAddress => V1.SaveThreatListResult.InvalidAddress,
            ThreatListError.TooMany => V1.SaveThreatListResult.TooMany,
            _ => throw new UnreachableException(),
        },
        List = change.List is { } list ? ToMessage(list) : null,
    };
}
