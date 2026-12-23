namespace Secuvara.Server.Storage;

internal sealed class InsecureDirectoryException(string directory)
    : Exception($"'{directory}' must belong to, and only be accessible by, the account the server runs as.");
