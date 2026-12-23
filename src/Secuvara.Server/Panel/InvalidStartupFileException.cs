namespace Secuvara.Server.Panel;

internal sealed class InvalidStartupFileException(string message, Exception? innerException = null)
    : Exception(message, innerException);
