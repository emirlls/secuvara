namespace Secuvara.Application.Access;

public enum Permission
{
    ViewIncidents,

    /// <summary>Evidence contains excerpts of logs, such as account names.</summary>
    ViewEvidence,
    HandleIncidents,
    ApproveGateways,

    /// <summary>Whoever may do this decides what is not reported.</summary>
    ManageExceptions,
    ExportReports,

    /// <summary>Whoever may do this decides who cannot reach the machines.</summary>
    BlockAddresses,

    /// <summary>Whoever may do this decides which attacks count as allowed.</summary>
    ManagePentests,
    ManageSettings,

    /// <summary>Whoever may do this decides which machines are watched.</summary>
    ManageSensors,
    ManageUsers,
    ViewAudit,
}

public static class RolePermissions
{
    private static readonly Dictionary<UserRole, Permission[]> s_permissions = new()
    {
        [UserRole.Viewer] = [Permission.ViewIncidents],
        [UserRole.Analyst] =
        [
            Permission.ViewIncidents,
            Permission.ViewEvidence,
            Permission.HandleIncidents,
            Permission.ApproveGateways,
            Permission.ManageExceptions,
            Permission.ExportReports,
            Permission.BlockAddresses,
        ],
        [UserRole.Administrator] = Enum.GetValues<Permission>(),
    };

    public static IReadOnlyList<Permission> Of(UserRole role) => s_permissions[role];

    public static bool Allows(UserRole role, Permission permission) => Of(role).Contains(permission);
}
