using System.Text;
using Secuvara.Cli;
using Secuvara.Contracts.Ipc;

// Older Windows consoles default to a code page that cannot show every translated character.
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

return await CommandLine.RunAsync(
    args,
    IpcEndpoint.FromEnvironment(),
    Console.Out,
    Console.Error,
    CancellationToken.None);
