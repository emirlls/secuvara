using System.CommandLine;
using System.Globalization;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class IncidentsCommand
{
    private const int DefaultLimit = 20;
    private const int MaxLimit = 1000;

    private static string Language => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    public static Command Create(IpcEndpoint endpoint) => new("incidents", Text.IncidentsDescription)
    {
        CreateList(endpoint),
        CreateShow(endpoint),
    };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var limit = new Option<int>("--limit")
        {
            Description = Text.LimitOptionDescription,
            DefaultValueFactory = _ => DefaultLimit,
        };
        limit.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is < 1 or > MaxLimit)
            {
                result.AddError(Text.InvalidLimit(MaxLimit));
            }
        });

        var command = new Command("list", Text.IncidentsListDescription) { limit, json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            (client, options) => client.ListIncidentsAsync(
                new ListIncidentsRequest { Language = Language, Limit = result.GetValue(limit) }, options),
            result.GetValue(json) ? IncidentReport.ToJson : IncidentText.Describe,
            result.InvocationConfiguration.Output,
            result.InvocationConfiguration.Error,
            cancellationToken));

        return command;
    }

    private static Command CreateShow(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var id = new Argument<long>("id") { Description = Text.IncidentIdDescription };
        var command = new Command("show", Text.IncidentsShowDescription) { id, json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            (client, options) => client.GetIncidentAsync(
                new GetIncidentRequest { Id = result.GetValue(id), Language = Language }, options),
            result.GetValue(json) ? IncidentReport.ToJson : IncidentText.Describe,
            result.InvocationConfiguration.Output,
            result.InvocationConfiguration.Error,
            cancellationToken,
            notFound: Text.IncidentNotFound(result.GetValue(id))));

        return command;
    }
}
