using System.CommandLine;
using System.Globalization;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Startup;

namespace Secuvara.Cli.Commands;

/// <summary>Does the first steps after the installation, with questions or with a file. Can be repeated.</summary>
internal static class SetupCommand
{
    private const string Language = "language";
    private const string UpdatesCheck = "updates.check";
    private const string SmtpHost = "smtp.host";
    private const string SmtpPort = "smtp.port";
    private const string SmtpSecurity = "smtp.security";
    private const string SmtpUser = "smtp.user";
    private const string SmtpSenderAddress = "smtp.senderAddress";

    private static readonly TimeSpan s_startTimeout = TimeSpan.FromMinutes(2);

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine)
    {
        var file = new Option<string>("--config") { Description = Text.SetupFileDescription };
        var command = new Command("setup", Text.SetupDescription) { file };

        command.SetAction((result, cancellationToken) => LocalCall.RunAsync(result, async () =>
        {
            if (File.Exists(machine.ConnectionFile))
            {
                throw new RefusedException(ExitCode.InvalidValue, Text.JoinedElsewhere);
            }

            // A mistake in the file should be found before anything happens.
            var plan = result.GetValue(file) is { } path ? JsonFile.Read<SetupFile>(path) : null;
            var output = result.InvocationConfiguration.Output;

            await StartAsync(endpoint, machine, cancellationToken);

            if (plan is null)
            {
                await new Questions(endpoint, machine, output, result.InvocationConfiguration.Error).AskAsync(cancellationToken);
            }
            else
            {
                await ApplyAsync(endpoint, machine, plan, output, cancellationToken);
            }

            await output.WriteLineAsync(Text.SetupDone(FindPanelAddress(machine)));
            return ExitCode.Success;
        }));

        return command;
    }

    private static async Task StartAsync(IpcEndpoint endpoint, LocalMachine machine, CancellationToken cancellationToken)
    {
        try
        {
            await GetSettingsAsync(endpoint, cancellationToken);
        }
        catch (RefusedException exception) when (exception.ExitCode == ExitCode.ServiceUnavailable)
        {
            machine.Services.Start(ServiceNames.Server);
            machine.Services.Start(ServiceNames.Sensor);
            await ServerCall.WaitAsync(endpoint, s_startTimeout, cancellationToken);
        }
    }

    private static async Task ApplyAsync(
        IpcEndpoint endpoint, LocalMachine machine, SetupFile plan, TextWriter output, CancellationToken cancellationToken)
    {
        // Always in this order, whether they are still needed or not, so that a script can rely on it.
        var password = plan.Administrator is null ? null : machine.ReadNewSecret(Text.PasswordPrompt);
        var settings = plan.Settings ?? new Dictionary<string, string>();
        var mailPassword = string.IsNullOrEmpty(settings.GetValueOrDefault(SmtpUser))
            ? null
            : machine.ReadNewSecret(Text.MailPasswordPrompt);

        var current = await GetSettingsAsync(endpoint, cancellationToken);
        await ConfigCommand.SaveAsync(endpoint, settings, current.Version, cancellationToken);

        if (mailPassword is not null)
        {
            await SmtpCommand.SetPasswordAsync(endpoint, mailPassword, cancellationToken);
        }

        foreach (var address in plan.Recipients ?? [])
        {
            var language = settings.GetValueOrDefault(Language) ?? Find(current, Language);
            await RecipientCommand.AddAsync(endpoint, address, language, cancellationToken);
        }

        if (plan.Administrator is not { } name)
        {
            return;
        }

        if ((await GetUsersAsync(endpoint, cancellationToken)).Any(user => IsCalled(user, name)))
        {
            await output.WriteLineAsync(Text.UserKept(name));
            return;
        }

        await UserCommand.CreateAsync(endpoint, name, password!, Role.Administrator, cancellationToken);
    }

    private static bool IsCalled(User user, string name) => string.Equals(user.Name, name, StringComparison.OrdinalIgnoreCase);

    private static Task<ListSettingsReply> GetSettingsAsync(IpcEndpoint endpoint, CancellationToken cancellationToken) =>
        ServerCall.AskAsync(
            endpoint,
            async (client, options) => await client.ListSettingsAsync(new ListSettingsRequest(), options),
            cancellationToken);

    private static async Task<IReadOnlyList<User>> GetUsersAsync(IpcEndpoint endpoint, CancellationToken cancellationToken) =>
        (await ServerCall.AskAsync(
            endpoint,
            async (client, options) => await client.ListUsersAsync(new ListUsersRequest(), options),
            cancellationToken)).Users;

    private static string Find(ListSettingsReply settings, string key) =>
        settings.Settings.Single(setting => setting.Key == key).Value;

    private static string FindPanelAddress(LocalMachine machine)
    {
        try
        {
            return StartupFile.Load(machine.StartupFile).Panel.PublicAddress;
        }
        catch (InvalidStartupFileException exception)
        {
            throw new RefusedException(ExitCode.InvalidValue, exception.Message);
        }
    }

    /// <param name="Settings">As in "config export". What is missing stays as it is.</param>
    /// <param name="Administrator">The name of the first administrator, whose password is not in the file.</param>
    /// <param name="Recipients">Who receives mails.</param>
    private sealed record SetupFile(
        IReadOnlyDictionary<string, string>? Settings = null,
        string? Administrator = null,
        IReadOnlyList<string>? Recipients = null);

    /// <summary>Asks a person. Every answer is saved at once, so nothing is lost when they stop.</summary>
    private sealed class Questions(IpcEndpoint endpoint, LocalMachine machine, TextWriter output, TextWriter error)
    {
        public async Task AskAsync(CancellationToken cancellationToken)
        {
            var settings = await GetSettingsAsync(endpoint, cancellationToken);
            var language = Find(settings, Language);

            await output.WriteLineAsync(Text.SetupWelcome);

            await RepeatAsync(async () =>
            {
                // Nobody has chosen anything yet, so the language of this terminal is the best guess.
                language = Ask(Text.AskLanguage, settings.Version == 0 ? LanguageOption.Default : language);
                await SaveAsync(new() { [Language] = language }, cancellationToken);
            });

            await AskForAdministratorAsync(cancellationToken);

            await RepeatAsync(() => SaveAsync(
                new()
                {
                    // Nobody has decided yet, so the better choice is proposed.
                    [UpdatesCheck] = Ask(Text.AskUpdates, settings.Version == 0 ? "on" : Find(settings, UpdatesCheck)),
                },
                cancellationToken));

            await output.WriteLineAsync(Text.SetupMail);
            await RepeatAsync(() => AskForMailAsync(settings, cancellationToken));

            if (Find(await GetSettingsAsync(endpoint, cancellationToken), SmtpHost).Length > 0)
            {
                await RepeatAsync(async () =>
                {
                    if (Ask(Text.AskRecipient, string.Empty) is { Length: > 0 } address)
                    {
                        await RecipientCommand.AddAsync(endpoint, address, language, cancellationToken);
                    }
                });
            }
        }

        private async Task AskForAdministratorAsync(CancellationToken cancellationToken)
        {
            var users = await GetUsersAsync(endpoint, cancellationToken);

            if (users.FirstOrDefault(user => user is { Role: Role.Administrator, IsEnabled: true }) is { } existing)
            {
                await output.WriteLineAsync(Text.UserKept(existing.Name));
                return;
            }

            await output.WriteLineAsync(Text.WeakPassword);
            await RepeatAsync(() => UserCommand.CreateAsync(
                endpoint,
                Ask(Text.AskAdministrator, "admin"),
                machine.ReadNewSecret(Text.PasswordPrompt),
                Role.Administrator,
                cancellationToken));
        }

        private async Task AskForMailAsync(ListSettingsReply settings, CancellationToken cancellationToken)
        {
            var host = Ask(Text.AskMailServer, Find(settings, SmtpHost));

            if (host.Length == 0)
            {
                return;
            }

            var user = Ask(Text.AskMailUser, Find(settings, SmtpUser));
            await SaveAsync(
                new()
                {
                    [SmtpHost] = host,
                    [SmtpPort] = Ask(Text.AskMailPort, Find(settings, SmtpPort)),
                    [SmtpSecurity] = Ask(Text.AskMailSecurity, Find(settings, SmtpSecurity)),
                    [SmtpUser] = user,
                    [SmtpSenderAddress] = Ask(Text.AskMailSender, Find(settings, SmtpSenderAddress)),
                },
                cancellationToken);

            if (user.Length > 0)
            {
                await SmtpCommand.SetPasswordAsync(
                    endpoint, machine.ReadNewSecret(Text.MailPasswordPrompt), cancellationToken);
            }
        }

        private async Task SaveAsync(Dictionary<string, string> changes, CancellationToken cancellationToken) =>
            await ConfigCommand.SaveAsync(
                endpoint, changes, (await GetSettingsAsync(endpoint, cancellationToken)).Version, cancellationToken);

        /// <summary>Asks again after an answer that was not accepted.</summary>
        private async Task RepeatAsync(Func<Task> ask)
        {
            while (true)
            {
                try
                {
                    await ask();
                    return;
                }
                catch (RefusedException exception) when (exception.ExitCode == ExitCode.InvalidValue)
                {
                    await error.WriteLineAsync(exception.Message);
                }
            }
        }

        private string Ask(string question, string proposal)
        {
            var prompt = string.Create(
                CultureInfo.CurrentCulture, $"{question}{(proposal.Length == 0 ? string.Empty : $" [{proposal}]")}: ");
            var answer = machine.ReadLine(prompt)?.Trim()
                ?? throw new RefusedException(ExitCode.InvalidUsage, Text.NobodyAnswers);

            return answer.Length == 0 ? proposal : answer;
        }
    }
}
