using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>The password and the state of the mail server. Everything else is an ordinary setting.</summary>
internal static class SmtpCommand
{
    private const int SchemaVersion = 1;

    // The server gives up on a mail server after half a minute.
    private static readonly TimeSpan s_testTimeout = TimeSpan.FromSeconds(45);

    public static Command Create(IpcEndpoint endpoint, Func<string, string> readSecret) =>
        new("smtp", Text.SmtpDescription)
        {
            CreateSetPassword(endpoint, readSecret),
            CreateDeletePassword(endpoint),
            CreateTest(endpoint),
            CreateStatus(endpoint),
        };

    private static Command CreateSetPassword(IpcEndpoint endpoint, Func<string, string> readSecret)
    {
        var command = new Command("set-password", Text.SmtpSetPasswordDescription);

        command.SetAction(async (result, cancellationToken) =>
        {
            var password = readSecret(Text.PasswordPrompt);

            // To the server, an empty password means that there is none anymore.
            if (password.Length == 0)
            {
                await result.InvocationConfiguration.Error.WriteLineAsync(Text.PasswordEmpty);
                return ExitCode.InvalidValue;
            }

            return await ChangePasswordAsync(endpoint, result, password, cancellationToken);
        });

        return command;
    }

    private static Command CreateDeletePassword(IpcEndpoint endpoint)
    {
        var command = new Command("delete-password", Text.SmtpDeletePasswordDescription);

        command.SetAction((result, cancellationToken) =>
            ChangePasswordAsync(endpoint, result, string.Empty, cancellationToken));

        return command;
    }

    /// <exception cref="RefusedException">The password was not saved.</exception>
    public static async Task SetPasswordAsync(IpcEndpoint endpoint, string password, CancellationToken cancellationToken)
    {
        var request = new SetMailPasswordRequest { SystemUser = Caller.SystemUser, Password = password };
        var reply = await ServerCall.AskAsync(
            endpoint, async (client, options) => await client.SetMailPasswordAsync(request, options), cancellationToken);
        Describe(reply);
    }

    private static string Describe(SetMailPasswordReply reply) => reply.Result == ChangeResult.Saved
        ? Text.Saved
        : throw new RefusedException(ExitCode.InvalidValue, Text.PasswordRefused);

    private static Task<int> ChangePasswordAsync(
        IpcEndpoint endpoint, ParseResult result, string password, CancellationToken cancellationToken) =>
        ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.SetMailPasswordAsync(
                new SetMailPasswordRequest { SystemUser = Caller.SystemUser, Password = password }, options),
            Describe,
            cancellationToken);

    private static Command CreateTest(IpcEndpoint endpoint)
    {
        var to = new Option<string>("--to") { Description = Text.SmtpTestToDescription, Required = true };
        var language = LanguageOption.Create();
        var command = new Command("test", Text.SmtpTestDescription) { to, language };

        command.SetAction((result, cancellationToken) =>
        {
            var address = result.GetRequiredValue(to);

            return ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.SendTestMailAsync(
                    new SendTestMailRequest
                    {
                        Address = address,
                        Language = result.GetValue(language) ?? LanguageOption.Default,
                    },
                    options),
                reply => reply.Result switch
                {
                    TestMailResult.Sent => Text.TestSent(address),
                    TestMailResult.InvalidAddress =>
                        throw new RefusedException(ExitCode.InvalidValue, Text.InvalidAddress(address)),
                    TestMailResult.NotConfigured =>
                        throw new RefusedException(ExitCode.InvalidValue, Text.MailNotConfiguredHint),
                    _ => throw new RefusedException(ExitCode.MailNotSent, MailText.Describe(reply.Failure ?? new MailFailure())),
                },
                cancellationToken,
                timeout: s_testTimeout);
        });

        return command;
    }

    private static Command CreateStatus(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("status", Text.SmtpStatusDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.GetMailAsync(new GetMailRequest(), options),
            result.GetValue(json) ? ToJson : MailText.DescribeStatus,
            cancellationToken));

        return command;
    }

    private static string ToJson(GetMailReply reply) => Json.Write(new
    {
        SchemaVersion,
        reply.IsConfigured,
        reply.HasPassword,
        reply.IsEncrypted,
        reply.Waiting,
        reply.Failed,
        Mails = reply.Mails.Select(mail => new
        {
            mail.Address,
            mail.Subject,
            State = Json.Name(mail.State),
            CreatedAt = mail.CreatedAt.ToDateTimeOffset(),
            Failure = mail.Failure is { } failure ? Json.Name(failure.Code) : null,
            FailureDetail = mail.Failure is { Detail.Length: > 0 } ? mail.Failure.Detail : null,
        }),
    });
}
