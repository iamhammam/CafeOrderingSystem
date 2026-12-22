using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Enums;

namespace CafeOrdering.Tests;

public class TableAdminRuleTests
{
    private readonly Cafe _c = new();

    [Fact]
    public void Only_manager_can_disable_or_enable_tables()
    {
        var table = _c.NewTable();

        // Staff/Barista cannot disable
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.Disable(_c.Staff, Cafe.T0));
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.Disable(_c.Barista, Cafe.T0));
        Assert.False(table.IsDisabled);

        // Manager can disable
        table.Disable(_c.Manager, Cafe.T0);
        Assert.True(table.IsDisabled);
        Assert.Single(table.DomainEvents.OfType<TableDisabled>());

        // Staff/Barista cannot enable
        Cafe.FailsWith(DomainErrors.Forbidden, () => table.Enable(_c.Staff, Cafe.T0));
        Assert.True(table.IsDisabled);

        // Manager can enable
        table.Enable(_c.Manager, Cafe.T0);
        Assert.False(table.IsDisabled);
        Assert.Single(table.DomainEvents.OfType<TableEnabled>());
    }

    [Fact]
    public void Disabled_table_cannot_start_session()
    {
        var table = _c.NewTable();
        table.Disable(_c.Manager, Cafe.T0);

        Cafe.FailsWith(DomainErrors.TableDisabled, () => table.StartSession("abcdefghijklmnopqrstuvwxyz0123456789", Cafe.T0));
    }

    [Fact]
    public void Cannot_delete_table_with_sessions()
    {
        var table = _c.NewTable();
        table.StartSession("abcdefghijklmnopqrstuvwxyz0123456789", Cafe.T0);

        Cafe.FailsWith(DomainErrors.TableHasSessions, () => table.Delete(_c.Manager, Cafe.T0));
    }

    [Fact]
    public void Can_delete_empty_table()
    {
        var table = _c.NewTable();
        table.Delete(_c.Manager, Cafe.T0);
        Assert.Single(table.DomainEvents.OfType<TableDeleted>());
    }

    [Fact]
    public void Idempotent_disable_enable_raises_no_events()
    {
        var table = _c.NewTable();

        // Enable already enabled
        table.Enable(_c.Manager, Cafe.T0);
        Assert.Empty(table.DomainEvents.OfType<TableEnabled>());

        // Disable then disable again
        table.Disable(_c.Manager, Cafe.T0);
        table.ClearDomainEvents();
        table.Disable(_c.Manager, Cafe.T0);
        Assert.Empty(table.DomainEvents.OfType<TableDisabled>());
    }
}
