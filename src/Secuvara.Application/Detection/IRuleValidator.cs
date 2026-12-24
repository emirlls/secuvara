namespace Secuvara.Application.Detection;

public interface IRuleValidator
{
    /// <summary>Returns what is wrong with a rule in YAML, or null when it is correct.</summary>
    string? FindProblem(string content);
}
