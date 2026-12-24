using System.CommandLine;
using System.Globalization;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class ReportCommand
{
    private const int MaxDays = 365;

    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(1);

    public static Command Create(IpcEndpoint endpoint) => new("report", Text.ReportDescription)
    {
        CreateGenerate(endpoint),
    };

    private static Command CreateGenerate(IpcEndpoint endpoint)
    {
        var period = new Option<string>("--period")
        {
            Description = Text.ReportPeriodDescription,
            DefaultValueFactory = _ => "7d",
        };
        period.Validators.Add(result =>
        {
            if (ParseDays(result.GetValueOrDefault<string>()) is null)
            {
                result.AddError(Text.InvalidPeriod(MaxDays));
            }
        });
        var language = LanguageOption.Create();
        var format = new Option<string>("--format")
        {
            Description = Text.ReportFormatDescription,
            DefaultValueFactory = _ => "html",
        };
        format.AcceptOnlyFromAmong("html", "csv");
        var detail = new Option<string>("--detail")
        {
            Description = Text.RecipientDetailDescription,
            DefaultValueFactory = _ => "technical",
        };
        detail.AcceptOnlyFromAmong("summary", "technical");
        var output = new Option<string>("--output") { Description = Text.ReportOutputDescription };
        var command = new Command("generate", Text.ReportGenerateDescription) { period, language, format, detail, output };

        command.SetAction((result, cancellationToken) =>
        {
            var reportFormat = Enum.Parse<ReportFormat>(result.GetRequiredValue(format), ignoreCase: true);

            return ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.GenerateReportAsync(
                    new GenerateReportRequest
                    {
                        SystemUser = Caller.SystemUser,
                        Days = ParseDays(result.GetRequiredValue(period))!.Value,
                        Language = result.GetValue(language) ?? LanguageOption.Default,
                        Format = reportFormat,
                        Detail = Enum.Parse<DetailLevel>(result.GetRequiredValue(detail), ignoreCase: true),
                    },
                    options),
                reply => result.GetValue(output) is { } path
                    ? TextFile.Save(path, reply.Content, withMark: reportFormat == ReportFormat.Csv)
                    : reply.Content,
                cancellationToken,
                timeout: s_timeout);
        });

        return command;
    }

    private static int? ParseDays(string? period) =>
        period is [.. var number, 'd']
        && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var days)
        && days is >= 1 and <= MaxDays
            ? days
            : null;
}
