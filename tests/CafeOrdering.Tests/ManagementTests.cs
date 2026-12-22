using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Tests;

public class MenuItemTests
{
    private readonly Cafe _c = new();

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(1000.001)]
    [InlineData(1.2345)]
    public void Invalid_prices_are_rejected(double price)
    {
        Cafe.FailsWith(DomainErrors.Validation, () => MenuItem.Create("Tea", "Hot", (decimal)price, 3));
    }

    [Theory]
    [InlineData("", "Hot")]
    [InlineData("   ", "Hot")]
    [InlineData("Tea", "")]
    public void Name_and_category_are_required(string name, string category)
    {
        Cafe.FailsWith(DomainErrors.Validation, () => MenuItem.Create(name, category, 1m, 3));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(241)]
    public void Prep_time_must_be_sensible(int minutes)
    {
        Cafe.FailsWith(DomainErrors.Validation, () => MenuItem.Create("Tea", "Hot", 1m, minutes));
    }

    [Fact]
    public void Only_a_manager_can_change_prices_and_the_change_is_recorded()
    {
        Cafe.FailsWith(DomainErrors.Forbidden, () => _c.Latte.ChangePrice(_c.Staff, 9m, Cafe.T0));
        Cafe.FailsWith(DomainErrors.Forbidden, () => _c.Latte.ChangePrice(_c.Barista, 9m, Cafe.T0));
        Assert.Equal(2.500m, _c.Latte.Price);

        _c.Latte.ChangePrice(_c.Manager, 2.750m, Cafe.T0);

        Assert.Equal(2.750m, _c.Latte.Price);
        var e = Assert.Single(_c.Latte.DomainEvents.OfType<MenuItemPriceChanged>());
        Assert.Equal(2.500m, e.OldPrice);
        Assert.Equal(2.750m, e.NewPrice);
        Assert.Equal(_c.Manager.Id, e.ActorId);
    }

    [Fact]
    public void Unchanged_values_raise_no_events()
    {
        _c.Latte.ChangePrice(_c.Manager, 2.500m, Cafe.T0);
        _c.Latte.SetAvailability(_c.Barista, true, Cafe.T0);
        Assert.Empty(_c.Latte.DomainEvents);
    }

    [Fact]
    public void Barista_and_staff_can_mark_items_unavailable()
    {
        _c.Latte.SetAvailability(_c.Barista, false, Cafe.T0);
        Assert.False(_c.Latte.IsAvailable);
        Assert.Single(_c.Latte.DomainEvents.OfType<MenuItemAvailabilityChanged>());
    }
}

public class UserTests
{
    private readonly Cafe _c = new();

    [Fact]
    public void Manager_can_change_roles_and_activation_of_others()
    {
        _c.Staff.ChangeRole(_c.Manager, UserRole.Barista, Cafe.T0);
        _c.Staff.SetActive(_c.Manager, false, Cafe.T0);

        Assert.Equal(UserRole.Barista, _c.Staff.Role);
        Assert.False(_c.Staff.IsActive);
        Assert.Single(_c.Staff.DomainEvents.OfType<UserRoleChanged>());
        Assert.Single(_c.Staff.DomainEvents.OfType<UserActivationChanged>());
    }

    [Fact]
    public void Nobody_else_can_manage_users()
    {
        Cafe.FailsWith(DomainErrors.Forbidden, () => _c.Barista.ChangeRole(_c.Staff, UserRole.Manager, Cafe.T0));
        Cafe.FailsWith(DomainErrors.Forbidden, () => _c.Barista.SetActive(_c.Staff, false, Cafe.T0));
        Assert.Equal(UserRole.Barista, _c.Barista.Role);
    }

    [Fact]
    public void A_manager_cannot_lock_themselves_out()
    {
        Cafe.FailsWith(DomainErrors.Forbidden, () => _c.Manager.ChangeRole(_c.Manager, UserRole.Staff, Cafe.T0));
        Cafe.FailsWith(DomainErrors.Forbidden, () => _c.Manager.SetActive(_c.Manager, false, Cafe.T0));
    }

    [Fact]
    public void Name_is_required()
    {
        Cafe.FailsWith(DomainErrors.Validation, () => User.Create("  ", UserRole.Staff));
    }
}

public class TableSetupTests
{
    private readonly Cafe _c = new();

    [Theory]
    [InlineData("SHORT")]
    [InlineData("abc")]
    [InlineData("UPPERCASE123")]
    [InlineData("has space 12")]
    public void Invalid_table_codes_are_rejected(string code)
    {
        Cafe.FailsWith(DomainErrors.Validation, () => Table.Create(code, 1, "Hall", "123456"));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    public void Invalid_pins_are_rejected(string pin)
    {
        Cafe.FailsWith(DomainErrors.Validation, () => Table.Create("abcdefgh2345", 1, "Hall", pin));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10000)]
    public void Table_number_must_be_in_range(int number)
    {
        Cafe.FailsWith(DomainErrors.Validation, () => Table.Create("abcdefgh2345", number, "Hall", "123456"));
    }

    [Fact]
    public void New_tables_start_available_without_a_session()
    {
        var table = _c.NewTable(3);
        Assert.Equal(TableStatus.Available, table.Status);
        Assert.Null(table.CurrentSession);
        Assert.Equal(3, table.TableNumber);
    }

    [Fact]
    public void Manager_assigns_staff_and_the_change_is_recorded()
    {
        var table = _c.NewTable();

        table.AssignStaff(_c.Manager, _c.Staff, Cafe.T0);

        Assert.Equal(_c.Staff.Id, table.AssignedStaffId);
        var e = Assert.Single(table.DomainEvents.OfType<TableStaffAssigned>());
        Assert.Equal(_c.Manager.Id, e.ActorId);
        Assert.Equal(_c.Staff.Id, e.NewStaffId);
    }

    [Fact]
    public void Only_managers_assign_and_only_to_active_non_baristas()
    {
        var table = _c.NewTable();
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.AssignStaff(_c.Staff, _c.Staff, Cafe.T0));
        Cafe.FailsWith(DomainErrors.Validation, () => table.AssignStaff(_c.Manager, _c.Barista, Cafe.T0));

        var gone = User.Create("Gone", UserRole.Staff);
        gone.SetActive(_c.Manager, false, Cafe.T0);
        Cafe.FailsWith(DomainErrors.Validation, () => table.AssignStaff(_c.Manager, gone, Cafe.T0));
        Assert.Null(table.AssignedStaffId);
    }

    [Fact]
    public void Re_assigning_the_same_staff_member_raises_nothing()
    {
        var table = _c.NewTable();
        table.AssignStaff(_c.Manager, _c.Staff, Cafe.T0);
        table.ClearDomainEvents();

        table.AssignStaff(_c.Manager, _c.Staff, Cafe.T0);

        Assert.Empty(table.DomainEvents);
    }
}
