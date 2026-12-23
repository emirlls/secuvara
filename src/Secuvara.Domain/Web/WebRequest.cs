namespace Secuvara.Domain.Web;

/// <summary>A request as a web server logged it.</summary>
/// <param name="Method">Such as GET.</param>
/// <param name="Target">The path and, after a question mark, the parameters. Still encoded.</param>
/// <param name="Status">The status code of the answer.</param>
/// <param name="UserAgent">What the client calls itself, or null when it did not say.</param>
public sealed record WebRequest(string Method, string Target, int Status, string? UserAgent)
{
    private const string Mask = "***";

    public string Path => Target.Split('?', 2)[0];

    /// <summary>The path as the web server understands it.</summary>
    public string DecodedPath => UrlText.Decode(Path);

    internal IReadOnlyList<WebParameter> Parameters =>
        Target.Split('?', 2) is [_, { Length: > 0 } query] ? [.. query.Split('&').Select(WebParameter.Parse)] : [];

    /// <summary>
    /// Describes the request for the evidence. Values of parameters are often personal or secret,
    /// so only those that are an attack themselves are shown.
    /// </summary>
    public string Describe()
    {
        var parameters = Parameters.Select(parameter =>
            WebRequestClassifier.IsAttack(parameter.Value) ? parameter.Text : parameter.Mask(Mask));
        var query = Target.Contains('?', StringComparison.Ordinal) ? $"?{string.Join('&', parameters)}" : string.Empty;
        var userAgent = UserAgent is null ? string.Empty : $" \"{UserAgent}\"";

        return $"{Method} {Path}{query} {Status}{userAgent}";
    }
}

/// <param name="Text">The whole parameter as it was sent.</param>
/// <param name="Name">Null when the parameter is nothing but a value.</param>
/// <param name="Value">Still encoded.</param>
internal sealed record WebParameter(string Text, string? Name, string Value)
{
    public static WebParameter Parse(string text) =>
        text.Split('=', 2) is [var name, var value] ? new(text, name, value) : new(text, null, text);

    public string Mask(string mask) => Name is null ? mask : $"{Name}={mask}";
}
