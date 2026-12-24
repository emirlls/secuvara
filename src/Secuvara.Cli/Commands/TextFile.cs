using System.Text;
using Secuvara.Cli.Resources;

namespace Secuvara.Cli.Commands;

internal static class TextFile
{
    /// <summary>Writes a file and returns the message about it.</summary>
    /// <param name="path">Where to write.</param>
    /// <param name="content">The text.</param>
    /// <param name="withMark">Whether to start with the mark by which spreadsheets recognize the encoding.</param>
    public static string Save(string path, string content, bool withMark = false)
    {
        try
        {
            File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: withMark));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.CannotWriteFile(path));
        }

        return Text.ReportSaved(Path.GetFullPath(path));
    }
}
