using Secuvara.Application.Detection;

namespace Secuvara.Infrastructure.Rules;

internal sealed class RuleValidator : IRuleValidator
{
    public string? FindProblem(string content)
    {
        try
        {
            RuleParser.Parse(content);
            return null;
        }
        catch (InvalidRuleException exception)
        {
            return exception.Message;
        }
    }
}
