using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Domain.Authorization;

public enum Permission
{
    PrepareOrders,
    ServeOrders,
    CancelOrders,
    HandleServiceRequests,
    ConfirmPayments,
    ResetTables,
    ToggleMenuAvailability,
    ManageTables,
    ManageMenu,
    ManageUsers,
    ViewAnalytics,
    ViewAuditLog
}

/// <summary>Role -> permission matrix. Enforced inside the domain methods so no layer can bypass it.</summary>
public static class RolePolicy
{
    private static readonly Dictionary<UserRole, HashSet<Permission>> Map = new()
    {
        [UserRole.Manager] = Enum.GetValues<Permission>().ToHashSet(),
        [UserRole.Staff] = new HashSet<Permission>
        {
            Permission.ServeOrders,
            Permission.CancelOrders,
            Permission.HandleServiceRequests,
            Permission.ConfirmPayments,
            Permission.ResetTables,
            Permission.ToggleMenuAvailability
        },
        [UserRole.Barista] = new HashSet<Permission>
        {
            Permission.PrepareOrders,
            Permission.ToggleMenuAvailability
        }
    };

    public static bool Can(UserRole role, Permission permission) =>
        Map.TryGetValue(role, out var set) && set.Contains(permission);

    public static IReadOnlyCollection<Permission> PermissionsFor(UserRole role) =>
        Map.TryGetValue(role, out var set) ? set.ToArray() : Array.Empty<Permission>();
}
