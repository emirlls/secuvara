using System.Globalization;
using System.Text;
using Secuvara.Application.Access;
using Secuvara.Application.Reports;
using Secuvara.Domain.Notifications;

namespace Secuvara.Server.Panel.Endpoints;

internal static class ReportEndpoints
{
    private const int DefaultDays = 7;

    public static void MapReports(this IEndpointRouteBuilder api)
    {
        api.MapGet("/reports/preview", PreviewAsync).Require(Permission.ViewIncidents);
        api.MapGet("/reports/file", DownloadAsync).Require(Permission.ExportReports);
    }

    private static async Task<IResult> PreviewAsync(
        SecurityReports reports,
        CancellationToken cancellationToken,
        int days = DefaultDays,
        string language = "en",
        string detail = nameof(DetailLevel.Technical)) =>
        reports.LastDays(days) is { } period && TryParse<DetailLevel>(detail, out var level)
            ? Results.Ok(await reports.CreateAsync(period, language, level, cancellationToken))
            : Results.BadRequest(new ApiError("invalid"));

    private static async Task<IResult> DownloadAsync(
        HttpContext context,
        SecurityReports reports,
        Edition edition,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        int days = DefaultDays,
        string language = "en",
        string detail = nameof(DetailLevel.Technical),
        string format = nameof(ReportFormat.Html))
    {
        if (reports.LastDays(days) is not { } period
            || !TryParse<DetailLevel>(detail, out var level)
            || !TryParse<ReportFormat>(format, out var fileFormat))
        {
            return Results.BadRequest(new ApiError("invalid"));
        }

        var content = await reports.ExportAsync(context.GetActor(), period, fileFormat, language, level, cancellationToken);
        var date = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Spreadsheets need the mark at the start to recognize the encoding.
        return fileFormat == ReportFormat.Csv
            ? Results.File([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(content)], "text/csv", $"{edition.NameFile(date)}.csv")
            : Results.File(Encoding.UTF8.GetBytes(content), "text/html", $"{edition.NameFile(date)}.html");
    }

    private static bool TryParse<T>(string value, out T result) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out result) && Enum.IsDefined(result);
}
