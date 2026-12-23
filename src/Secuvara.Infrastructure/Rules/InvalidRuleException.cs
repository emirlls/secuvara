namespace Secuvara.Infrastructure.Rules;

internal sealed class InvalidRuleException(string message, Exception? innerException = null)
    : Exception(message, innerException);
