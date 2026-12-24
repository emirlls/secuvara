namespace Secuvara.Contracts.Startup;

public sealed class InvalidStartupFileException(string message, Exception? innerException = null)
    : Exception(message, innerException);
