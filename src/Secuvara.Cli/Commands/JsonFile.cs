using System.Text.Json;
using System.Text.Json.Serialization;
using Secuvara.Cli.Resources;

namespace Secuvara.Cli.Commands;

/// <summary>A file that somebody wrote or changed by hand, so mistakes in it are named.</summary>
internal static class JsonFile
{
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <exception cref="RefusedException">The file cannot be read or is not what it should be.</exception>
    public static T Read<T>(string path) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), s_options)
                ?? throw new RefusedException(ExitCode.InvalidValue, Text.InvalidFile(path, "null"));
        }
        catch (JsonException exception)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.InvalidFile(path, exception.Message));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.CannotReadFile(path));
        }
    }
}
