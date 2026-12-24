using Secuvara.Cli;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.UnitTests.Cli;

public sealed class SelfTestTracesTests
{
    [Theory]
    [InlineData("x@127.0.0.1: Permission denied (publickey,password).", TraceState.Left)]
    [InlineData("x@127.0.0.1: Permission denied (publickey,keyboard-interactive).", TraceState.Left)]
    [InlineData("Permission denied, please try again.\r\nx@127.0.0.1: Permission denied (password).", TraceState.Left)]
    [InlineData("x@127.0.0.1: Permission denied (publickey).", TraceState.NothingToTest)]
    [InlineData("kex_exchange_identification: Connection closed by remote host", TraceState.Failed)]
    [InlineData("", TraceState.Failed)]
    public void Understands_what_ssh_says(string output, TraceState expected) =>
        Assert.Equal(expected, SelfTestTraces.JudgeSsh(output));
}
