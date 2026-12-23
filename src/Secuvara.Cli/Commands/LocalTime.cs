using System.Globalization;
using Google.Protobuf.WellKnownTypes;

namespace Secuvara.Cli.Commands;

internal static class LocalTime
{
    public static string Format(Timestamp timestamp) =>
        timestamp.ToDateTimeOffset().ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
