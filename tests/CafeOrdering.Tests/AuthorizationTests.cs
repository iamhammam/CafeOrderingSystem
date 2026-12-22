using CafeOrdering.Domain.Authorization;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Tests;

public class AuthorizationTests
{
    private static readonly Permission[] All = Enum.GetValues<Permission>();

    [Fact]
    public void Manager_has_every_permission()
    {
        Assert.All(All, p => Assert.True(RolePolicy.Can(UserRole.Manager, p), p.ToString()));
    }

    [Fact]
    public void Barista_can_only_prepare_orders_and_toggle_availability()
    {
        var allowed = new[] { Permission.PrepareOrders, Permission.ToggleMenuAvailability };
        foreach (var p in All) Assert.Equal(allowed.Contains(p), RolePolicy.Can(UserRole.Barista, p));
    }

    [Fact]
    public void Staff_serves_collects_payment_and_resets_tables_but_never_manages_the_business()
    {
        var allowed = new[]
        {
            Permission.ServeOrders, Permission.CancelOrders, Permission.HandleServiceRequests,
            Permission.ConfirmPayments, Permission.ResetTables, Permission.ToggleMenuAvailability
        };
        foreach (var p in All) Assert.Equal(allowed.Contains(p), RolePolicy.Can(UserRole.Staff, p));
    }

    [Fact]
    public void Inactive_users_have_no_permissions()
    {
        var manager = User.Create("Boss", UserRole.Manager);
        var staff = User.Create("Sami", UserRole.Staff);
        staff.SetActive(manager, false, Cafe.T0);

        Assert.All(All, p => Assert.False(staff.Can(p)));
    }
}
