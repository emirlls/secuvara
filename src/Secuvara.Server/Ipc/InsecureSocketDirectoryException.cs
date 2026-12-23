namespace Secuvara.Server.Ipc;

internal sealed class InsecureSocketDirectoryException(string directory)
    : Exception($"'{directory}' must only be accessible by the account the server runs as (mode 0700).");
