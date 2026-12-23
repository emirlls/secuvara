using Secuvara.Application.Documents;

namespace Secuvara.UnitTests.Documents;

public sealed class CsvTests
{
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\r\nlines", "\"two\r\nlines\"")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\t=1", "'\t=1")]
    [InlineData("=HYPERLINK(\"http://x\",\"y\")", "\"'=HYPERLINK(\"\"http://x\"\",\"\"y\"\")\"")]
    public void Cells_are_quoted_and_cannot_run_as_formulas(string value, string expected) =>
        Assert.Equal($"H\r\n{expected}\r\n", Csv.Write(',', [["H"], [value]]));

    [Fact]
    public void The_separator_is_the_one_that_is_quoted() =>
        Assert.Equal("a,b;\"c;d\"\r\n", Csv.Write(';', [["a,b", "c;d"]]));
}
