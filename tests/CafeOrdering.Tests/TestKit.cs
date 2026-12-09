using CafeOrdering.Application.Pricing;
using CafeOrdering.Application.Security;
using CafeOrdering.Domain.Common;
using CafeOrdering.Domain.Enums;
using CafeOrdering.Domain.Events;
using CafeOrdering.Domain.Menu;
using CafeOrdering.Domain.Ordering;
using CafeOrdering.Domain.Tables;
using CafeOrdering.Domain.Users;

namespace CafeOrdering.Tests;

/// <summary>Shared builders so each test reads like a story.</summary>
internal sealed class Cafe
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    public SecureTokenGenerator Tokens { get; } = new();
    public PricingEngine Pricing { get; } = new(new PricingOptions());

    public User Manager { get; } = User.Create("Mona (Manager)", UserRole.Manager);
    public User Staff { get; } = User.Create("Sami (Staff)", UserRole.Staff);
    public User Barista { get; } = User.Create("Bassam (Barista)", UserRole.Barista);

    public MenuItem Latte { get; } = MenuItem.Create("Latte", "Coffee", 2.500m, 4);
    public MenuItem Cake { get; } = MenuItem.Create("Chocolate Cake", "Dessert", 3.250m, 2);

    public Table NewTable(int number = 1) =>
        Table.Create(Tokens.NewTableCode(), number, "Main Hall", Tokens.NewJoinPin());

    public string StartSession(Table table, DateTimeOffset? at = null)
    {
        var token = Tokens.NewSessionToken();
        table.StartSession(token, at ?? T0);
        return token;
    }

    public static IReadOnlyCollection<OrderLine> Lines(params (MenuItem Item, int Qty)[] lines) =>
        lines.Select(l => new OrderLine(l.Item, l.Qty)).ToList();

    /// <summary>Occupied table with one pending order of 2 x Latte (5.000 sub-total).</summary>
    public (Table Table, string Token, Order Order) TableWithOrder()
    {
        var table = NewTable();
        var token = StartSession(table);
        var order = table.PlaceOrder(Lines((Latte, 2)), T0.AddMinutes(1));
        return (table, token, order);
    }

    /// <summary>Order served, bill requested (still unpaid).</summary>
    public (Table Table, string Token, Order Order) TableInBilling()
    {
        var (table, token, order) = TableWithOrder();
        ServeFully(order);
        table.RequestBill(Pricing, T0.AddMinutes(30));
        return (table, token, order);
    }

    public void ServeFully(Order order)
    {
        order.StartPreparing(Barista, T0.AddMinutes(2));
        order.MarkReady(Barista, T0.AddMinutes(6));
        order.MarkServed(Staff, T0.AddMinutes(8));
    }

    public string NewPin(Table table)
    {
        string pin;
        do { pin = Tokens.NewJoinPin(); } while (pin == table.CurrentSessionSecret);
        return pin;
    }

    /// <summary>All events raised anywhere inside the table aggregate (table, sessions, orders, invoice, requests).</summary>
    public static List<IDomainEvent> AllEvents(Table table)
    {
        var events = new List<IDomainEvent>(table.DomainEvents);
        foreach (var session in table.Sessions)
        {
            events.AddRange(session.DomainEvents);
            if (session.Invoice is not null) events.AddRange(session.Invoice.DomainEvents);
            foreach (var order in session.Orders) events.AddRange(order.DomainEvents);
            foreach (var request in session.ServiceRequests) events.AddRange(request.DomainEvents);
        }
        return events;
    }

    public static DomainException Fails(Action action) => Assert.Throws<DomainException>(action);

    public static void FailsWith(string code, Action action)
    {
        var ex = Assert.ThrowsAny<DomainException>(action);
        Assert.Equal(code, ex.Code);
    }
}
